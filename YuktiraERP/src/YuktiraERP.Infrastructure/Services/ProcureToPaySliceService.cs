using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Interfaces;
using Entities = YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class ProcureToPaySliceService : IProcureToPaySliceService
{
    private readonly YuktiraDbContext _db;
    private readonly INumberRangeService _numberRange;
    private readonly IStockLedgerService _stock;
    private readonly IUniversalJournalService _journal;
    private readonly IAccountDeterminationService _determination;
    private readonly IThreeWayMatchService _match;
    private readonly IExceptionWorklistService _exceptions;
    private readonly IElectronicSignatureService _signature;

    public ProcureToPaySliceService(
        YuktiraDbContext db,
        INumberRangeService numberRange,
        IStockLedgerService stock,
        IUniversalJournalService journal,
        IAccountDeterminationService determination,
        IThreeWayMatchService match,
        IExceptionWorklistService exceptions,
        IElectronicSignatureService signature)
    {
        _db = db;
        _numberRange = numberRange;
        _stock = stock;
        _journal = journal;
        _determination = determination;
        _match = match;
        _exceptions = exceptions;
        _signature = signature;
    }

    public async Task<P2PSliceResult> RunAsync(P2PSliceRequest req, CancellationToken ct = default)
    {
        var result = new P2PSliceResult();
        var now = DateTime.UtcNow;
        var total = req.Quantity * req.UnitPrice;

        var useTransaction = _db.Database.IsRelational();
        var tx = useTransaction ? await _db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            // ── 1. Purchase requisition ─────────────────────────────────────
            var prNumber = await _numberRange.GetNextNumberAsync(req.TenantId, "MM", "PR", now.Year);
            var pr = new Entities.PurchaseRequisitionEntity
            {
                TenantId = req.TenantId,
                PrNumber = prNumber,
                Date = now,
                Requestor = req.Actor,
                ItemName = req.MaterialName,
                Quantity = req.Quantity.ToString(CultureInfo.InvariantCulture),
                Amount = total,
                TotalAmount = total,
                ItemCount = 1,
                Status = "Approved"
            };
            _db.PurchaseRequisitions.Add(pr);
            await _db.SaveChangesAsync(ct);
            _db.PurchaseRequisitionItems.Add(new Entities.PurchaseRequisitionItemEntity
            {
                TenantId = req.TenantId,
                PurchaseRequisitionId = pr.Id,
                LineNumber = 1,
                MaterialName = req.MaterialName,
                MaterialCode = req.MaterialCode,
                Quantity = req.Quantity,
                UOM = req.UOM,
                UnitPrice = req.UnitPrice,
                TotalPrice = total,
                Plant = req.Plant,
                StorageLocation = req.StorageLocation,
                Status = "CONVERTED"
            });
            await _db.SaveChangesAsync(ct);
            result.PrNumber = prNumber;
            result.Steps.Add(new("Create PR", "SYNC", "EXISTS", prNumber, $"{req.Quantity} {req.UOM} @ {req.UnitPrice}"));

            // ── 2. PO from PR ───────────────────────────────────────────────
            var poNumber = await _numberRange.GetNextNumberAsync(req.TenantId, "MM", "PO", now.Year);
            var po = new Entities.PurchaseOrderEntity
            {
                TenantId = req.TenantId,
                PoNumber = poNumber,
                Date = now,
                VendorName = req.VendorName,
                VendorCode = req.VendorCode,
                ItemName = req.MaterialName,
                Quantity = req.Quantity.ToString(CultureInfo.InvariantCulture),
                Amount = total,
                TotalAmount = total,
                ItemCount = 1,
                Status = "Approved",
                PaymentTerms = "Net 30"
            };
            _db.PurchaseOrders.Add(po);
            await _db.SaveChangesAsync(ct);
            var poItem = new Entities.PurchaseOrderItemEntity
            {
                TenantId = req.TenantId,
                PurchaseOrderId = po.Id,
                LineNumber = 1,
                MaterialName = req.MaterialName,
                MaterialCode = req.MaterialCode,
                Quantity = req.Quantity,
                UOM = req.UOM,
                UnitPrice = req.UnitPrice,
                TotalPrice = total,
                Plant = req.Plant,
                StorageLocation = req.StorageLocation,
                Status = "OPEN"
            };
            _db.PurchaseOrderItems.Add(poItem);
            await _db.SaveChangesAsync(ct);
            pr.ConvertedPoNumber = poNumber;
            AddDocRef("PR", pr.Id, "PO", po.Id);
            await _db.SaveChangesAsync(ct);
            result.PoNumber = poNumber;
            result.Steps.Add(new("Convert PR to PO", "EVENT", "EXISTS", poNumber, $"PO from {prNumber}"));

            // ── 3. Goods receipt: movement into quality inspection ────────
            var grnNumber = await _numberRange.GetNextNumberAsync(req.TenantId, "MM", "GR", now.Year);
            var gr = new Entities.GoodsReceiptEntity
            {
                TenantId = req.TenantId,
                GrnNumber = grnNumber,
                Date = now,
                PoNumber = poNumber,
                MaterialName = req.MaterialName,
                QtyReceived = req.Quantity.ToString(CultureInfo.InvariantCulture),
                QtyAccepted = "",
                Status = "Posted"
            };
            _db.GoodsReceipts.Add(gr);
            await _db.SaveChangesAsync(ct);
            await _stock.PostMovementAsync(new StockMovementRequest
            {
                TenantId = req.TenantId,
                MaterialCode = req.MaterialCode,
                MaterialName = req.MaterialName,
                MovementType = "101",
                Quantity = req.Quantity,
                UOM = req.UOM,
                Plant = req.Plant,
                StorageLocation = req.StorageLocation,
                BatchNumber = req.BatchNumber,
                StockType = "QualityInspection",
                UnitPrice = req.UnitPrice,
                DocumentNumber = grnNumber,
                MovementNumber = "1",
                Reference = poNumber,
                PostedBy = req.Actor
            }, ct);
            poItem.ReceivedQty += req.Quantity;
            poItem.Status = "Received";
            AddDocRef("PO", po.Id, "GR", gr.Id);
            await _db.SaveChangesAsync(ct);
            result.GrnNumber = grnNumber;
            result.Steps.Add(new("Goods receipt (101 → QI)", "TXN", "EXISTS", grnNumber, "Movement posted to stock ledger"));

            // ── 4. Auto inspection lot (A3): specific plan, then generic ──
            var lotNumber = await _numberRange.GetNextNumberAsync(req.TenantId, "QM", "IL", now.Year);
            var plan = await _db.InspectionPlans
                    .FirstOrDefaultAsync(p => p.MaterialCode == req.MaterialCode && p.Status == "Active", ct)
                ?? await _db.InspectionPlans
                    .FirstOrDefaultAsync(p => p.MaterialCode == "" && p.Status == "Active", ct);

            var lot = new Entities.InspectionLotEntity
            {
                TenantId = req.TenantId,
                LotNumber = lotNumber,
                MaterialCode = req.MaterialCode,
                MaterialName = req.MaterialName,
                Plant = req.Plant,
                StorageLocation = req.StorageLocation,
                BatchNumber = req.BatchNumber,
                InspectionType = "01",
                OriginCode = "01",
                SourceModule = "MM",
                SourceReferenceId = gr.Id,
                SourceReferenceNumber = grnNumber,
                Quantity = req.Quantity.ToString(CultureInfo.InvariantCulture),
                LotQty = req.Quantity,
                BaseUOM = req.UOM,
                ReferenceOrderNumber = poNumber,
                InspectionPlanID = plan?.PlanId ?? "",
                InspectionPlanId = plan?.Id,
                Status = "InInspection",
                StartDate = now
            };
            _db.InspectionLots.Add(lot);
            await _db.SaveChangesAsync(ct);
            AddDocRef("GR", gr.Id, "InspectionLot", lot.Id);
            if (plan == null)
            {
                await _exceptions.RaiseAsync(req.TenantId, $"GR:{grnNumber}:no-plan", "MissingInspectionPlan",
                    "High", "QM", "GoodsReceipt", grnNumber, "GR without inspection plan", owner: "qm-clerk");
            }
            await _db.SaveChangesAsync(ct);
            result.LotNumber = lotNumber;
            result.Steps.Add(new("Auto inspection lot", "EVENT", plan == null ? "PARTIAL" : "EXISTS", lotNumber,
                plan == null ? "No plan found → exception worklist" : $"Plan {plan.PlanId}"));

            // ── 5. Record results ──────────────────────────────────────────
            var pass = req.MeasuredValue >= req.TargetMin && req.MeasuredValue <= req.TargetMax;
            _db.InspectionResults.Add(new Entities.InspectionResultEntity
            {
                TenantId = req.TenantId,
                ResultId = $"RES-{lotNumber}-1",
                LotId = lot.Id,
                LotNumber = lotNumber,
                Characteristic = plan?.Characteristic ?? "Default characteristic",
                MeasuredValue = req.MeasuredValue,
                NumericValue = req.MeasuredValue,
                TargetMin = req.TargetMin,
                TargetMax = req.TargetMax,
                Specification = $"{req.TargetMin}..{req.TargetMax}",
                Evaluation = pass ? "Pass" : "Fail",
                Valuation = pass ? "ACCEPT" : "REJECT",
                Status = pass ? "Passed" : "Failed",
                RecordedAt = now,
                InspectorID = req.Actor,
                Unit = req.UOM
            });
            lot.Inspected++;
            if (pass) lot.Passed++; else lot.Failed++;
            await _db.SaveChangesAsync(ct);
            result.Steps.Add(new("Record results", "SYNC", pass ? "EXISTS" : "MISSING", lotNumber,
                $"Measured {req.MeasuredValue} vs {req.TargetMin}..{req.TargetMax}"));

            // ── 6. Auto usage decision (A4) + e-signature (X5) ────────────
            var allPass = !await _db.InspectionResults.AnyAsync(r => r.LotId == lot.Id && r.Evaluation != "Pass", ct);
            var udCode = allPass ? "Accepted" : "Rejected";
            var ud = new Entities.UsageDecisionEntity
            {
                TenantId = req.TenantId,
                DecisionId = $"UD-{lotNumber}",
                LotId = lot.Id,
                LotNumber = lotNumber,
                MaterialName = req.MaterialName,
                UDCode = udCode,
                Decision = allPass ? "Accept" : "Reject",
                InspectorID = req.Actor,
                DecidedByUserId = req.Actor,
                DecidedAt = now,
                DecisionDate = now,
                UnrestrictedStock = allPass ? req.Quantity : 0m,
                BlockedStock = allPass ? 0m : req.Quantity
            };
            _db.UsageDecisions.Add(ud);
            lot.Status = "UDPosted";
            lot.EndDate = now;
            await _db.SaveChangesAsync(ct);

            await _signature.SignAsync(req.TenantId, "UsageDecision", ud.Id.ToString(), req.Actor,
                allPass ? "Approved inspection lot usage decision" : "Rejected inspection lot",
                "QA01", $"{lotNumber}|{udCode}|{req.Quantity}", req.Reauthenticated, ct);
            AddDocRef("InspectionLot", lot.Id, "UsageDecision", ud.Id);
            await _db.SaveChangesAsync(ct);
            result.UdCode = udCode;
            result.Steps.Add(new("Auto usage decision + e-signature", "TXN", "EXISTS", udCode,
                allPass ? "Accepted" : "Rejected"));

            // ── 7. Stock posting + journal (same transaction) ─────────────
            var udDoc = $"UD-{ud.Id:N}";
            if (allPass)
            {
                await _stock.PostMovementAsync(new StockMovementRequest
                {
                    TenantId = req.TenantId, MaterialCode = req.MaterialCode, MaterialName = req.MaterialName,
                    MovementType = "322", Quantity = req.Quantity, UOM = req.UOM, Plant = req.Plant,
                    StorageLocation = req.StorageLocation, BatchNumber = req.BatchNumber,
                    StockType = "QualityInspection", UnitPrice = req.UnitPrice,
                    DocumentNumber = udDoc, MovementNumber = "1", Reference = lotNumber, PostedBy = req.Actor
                }, ct);
                await _stock.PostMovementAsync(new StockMovementRequest
                {
                    TenantId = req.TenantId, MaterialCode = req.MaterialCode, MaterialName = req.MaterialName,
                    MovementType = "321", Quantity = req.Quantity, UOM = req.UOM, Plant = req.Plant,
                    StorageLocation = req.StorageLocation, BatchNumber = req.BatchNumber,
                    StockType = "Unrestricted", UnitPrice = req.UnitPrice,
                    DocumentNumber = udDoc, MovementNumber = "2", Reference = lotNumber, PostedBy = req.Actor
                }, ct);

                var inventoryAccount = await _determination.ResolveAccountAsync(req.TenantId, "BSX", "*", "1200");
                var clearingAccount = await _determination.ResolveAccountAsync(req.TenantId, "WRX", "*", "2100");
                var post = await _journal.PostAsync(new JournalPostRequest
                {
                    CompanyCode = "1000",
                    FiscalYear = now.Year.ToString(),
                    DocumentDate = now,
                    PostingDate = now,
                    DocumentType = "WE",
                    Reference = lotNumber,
                    HeaderText = $"Goods receipt valuation {grnNumber} / lot {lotNumber}",
                    LineItems = new List<JournalLineItemRequest>
                    {
                        new() { GlAccount = inventoryAccount, DebitAmount = total, Currency = req.Currency, Plant = req.Plant, Material = req.MaterialCode, Description = "Inventory" },
                        new() { GlAccount = clearingAccount, CreditAmount = total, Currency = req.Currency, Description = "GR/IR clearing" }
                    }
                });
                if (!post.Success) throw new InvalidOperationException($"Journal posting failed: {post.Message}");
                result.JournalDocument = post.DocumentNumber;
                var journalGuid = await _db.UniversalJournals
                    .Where(j => j.DocumentNumber == post.DocumentNumber)
                    .Select(j => j.Id).FirstOrDefaultAsync(ct);
                if (journalGuid != Guid.Empty) AddDocRef("UsageDecision", ud.Id, "Journal", journalGuid);
                await _db.SaveChangesAsync(ct);
                result.Steps.Add(new("Stock QI → unrestricted (321) + journal", "TXN", "EXISTS", post.DocumentNumber,
                    $"Dr {inventoryAccount} / Cr {clearingAccount} {total}"));
            }
            else
            {
                await _stock.PostMovementAsync(new StockMovementRequest
                {
                    TenantId = req.TenantId, MaterialCode = req.MaterialCode, MaterialName = req.MaterialName,
                    MovementType = "322", Quantity = req.Quantity, UOM = req.UOM, Plant = req.Plant,
                    StorageLocation = req.StorageLocation, BatchNumber = req.BatchNumber,
                    StockType = "QualityInspection", UnitPrice = req.UnitPrice,
                    DocumentNumber = udDoc, MovementNumber = "1", Reference = lotNumber, PostedBy = req.Actor
                }, ct);
                await _stock.PostMovementAsync(new StockMovementRequest
                {
                    TenantId = req.TenantId, MaterialCode = req.MaterialCode, MaterialName = req.MaterialName,
                    MovementType = "QM-UD-BLOCKED", Quantity = req.Quantity, UOM = req.UOM, Plant = req.Plant,
                    StorageLocation = req.StorageLocation, BatchNumber = req.BatchNumber,
                    StockType = "Blocked", UnitPrice = req.UnitPrice,
                    DocumentNumber = udDoc, MovementNumber = "2", Reference = lotNumber, PostedBy = req.Actor
                }, ct);

                _db.QualityNotifications.Add(new Entities.QualityNotificationEntity
                {
                    TenantId = req.TenantId,
                    NotificationNumber = $"QN-{lotNumber}",
                    NotificationType = "Q1",
                    Description = $"Inspection failed for lot {lotNumber}",
                    MaterialCode = req.MaterialCode,
                    MaterialName = req.MaterialName,
                    Plant = req.Plant,
                    LotId = lot.Id,
                    Status = "NEW",
                    Priority = "High"
                });
                await _db.SaveChangesAsync(ct);
                result.Steps.Add(new("Stock QI → blocked + QM notification", "TXN", "EXISTS", $"QN-{lotNumber}",
                    "Rejected stock blocked"));
            }

            // ── 8. AP invoice with 3-way match + AP journal ───────────────
            var apNumber = await _numberRange.GetNextNumberAsync(req.TenantId, "FI", "AP", now.Year);
            var invoice = new Entities.InvoiceVerificationEntity
            {
                TenantId = req.TenantId,
                InvoiceNumber = apNumber,
                Date = now,
                PoNumber = poNumber,
                VendorName = req.VendorName,
                Amount = total,
                Status = "Pending"
            };
            _db.InvoiceVerifications.Add(invoice);
            await _db.SaveChangesAsync(ct);

            var match = await _match.PerformMatchAsync(invoice.Id);
            result.ApInvoiceNumber = apNumber;
            if (!allPass)
            {
                // Quality gate: rejected goods must not be paid.
                invoice.Status = "Blocked";
                result.Steps.Add(new("AP invoice", "SYNC", "EXISTS", apNumber,
                    "Blocked: inspection rejected (quality hold)"));
            }
            else if (match.IsMatch)
            {
                invoice.MatchedAmount = total;
                invoice.Status = "Matched";
                var apAccount = await _determination.ResolveAccountAsync(req.TenantId, "AP", "*", "2000");
                var clearingAccount = await _determination.ResolveAccountAsync(req.TenantId, "WRX", "*", "2100");
                var apPost = await _journal.PostAsync(new JournalPostRequest
                {
                    CompanyCode = "1000",
                    FiscalYear = now.Year.ToString(),
                    DocumentDate = now,
                    PostingDate = now,
                    DocumentType = "KR",
                    Reference = apNumber,
                    HeaderText = $"AP invoice {apNumber} for {poNumber}",
                    LineItems = new List<JournalLineItemRequest>
                    {
                        new() { GlAccount = clearingAccount, DebitAmount = total, Currency = req.Currency, Description = "GR/IR clearing" },
                        new() { GlAccount = apAccount, CreditAmount = total, Currency = req.Currency, Description = "Vendor payable" }
                    }
                });
                if (!apPost.Success) throw new InvalidOperationException($"AP journal failed: {apPost.Message}");
                result.ApJournalDocument = apPost.DocumentNumber;
                poItem.InvoicedQty = req.Quantity;
                poItem.Status = "Closed";
                AddDocRef("GR", gr.Id, "APInvoice", invoice.Id);
                result.Steps.Add(new("AP invoice 3-way match + journal", "TXN", "EXISTS", apNumber,
                    $"Matched; Dr {clearingAccount} / Cr {apAccount}"));
            }
            else
            {
                invoice.Status = "Blocked";
                result.Steps.Add(new("AP invoice 3-way match", "SYNC", "PARTIAL", apNumber,
                    $"Blocked: {match.OverallStatus}"));
            }
            await _db.SaveChangesAsync(ct);

            if (tx != null) await tx.CommitAsync(ct);
            result.Success = true;
        }
        catch (Exception ex)
        {
            if (tx != null) await tx.RollbackAsync(ct);
            result.Success = false;
            result.Error = ex.Message;
        }
        finally
        {
            if (tx != null) await tx.DisposeAsync();
        }

        return result;
    }

    private void AddDocRef(string sourceType, Guid sourceId, string targetType, Guid targetId)
    {
        _db.DocumentReferences.Add(new DocumentReference
        {
            SourceDocType = sourceType,
            SourceDocId = sourceId,
            TargetDocType = targetType,
            TargetDocId = targetId,
            LinkType = DocumentFlowType.Successor
        });
    }

    public async Task<P2PSimulateResult> SimulateAsync(P2PSliceRequest req, CancellationToken ct = default)
    {
        var result = new P2PSimulateResult { IsValid = true };
        var now = DateTime.UtcNow;
        var total = req.Quantity * req.UnitPrice;

        if (req.Quantity <= 0 || req.UnitPrice <= 0)
        {
            result.IsValid = false;
            result.Errors.Add("Quantity and unit price must be positive.");
            return result;
        }

        var pass = req.MeasuredValue >= req.TargetMin && req.MeasuredValue <= req.TargetMax;
        result.Preview.Add($"GR: +{req.Quantity} {req.UOM} into QualityInspection (101)");
        result.Preview.Add(pass
            ? $"UD accept: -{req.Quantity} QI (322) / +{req.Quantity} unrestricted (321)"
            : $"UD reject: -{req.Quantity} QI (322) / +{req.Quantity} blocked; QM notification; AP blocked");

        if (pass)
        {
            var inventoryAccount = await _determination.ResolveAccountAsync(req.TenantId, "BSX", "*", "1200");
            var clearingAccount = await _determination.ResolveAccountAsync(req.TenantId, "WRX", "*", "2100");
            var apAccount = await _determination.ResolveAccountAsync(req.TenantId, "AP", "*", "2000");

            var valuation = await _journal.SimulateAsync(new JournalSimulateRequest
            {
                CompanyCode = "1000",
                PostingDate = now,
                DocumentType = "WE",
                LineItems = new List<JournalLineItemRequest>
                {
                    new() { GlAccount = inventoryAccount, DebitAmount = total, Currency = req.Currency, Description = "Inventory" },
                    new() { GlAccount = clearingAccount, CreditAmount = total, Currency = req.Currency, Description = "GR/IR clearing" }
                }
            });
            var payable = await _journal.SimulateAsync(new JournalSimulateRequest
            {
                CompanyCode = "1000",
                PostingDate = now,
                DocumentType = "KR",
                LineItems = new List<JournalLineItemRequest>
                {
                    new() { GlAccount = clearingAccount, DebitAmount = total, Currency = req.Currency, Description = "GR/IR clearing" },
                    new() { GlAccount = apAccount, CreditAmount = total, Currency = req.Currency, Description = "Vendor payable" }
                }
            });

            result.JournalDebit = valuation.TotalDebit + payable.TotalDebit;
            result.JournalCredit = valuation.TotalCredit + payable.TotalCredit;
            result.IsValid = valuation.IsValid && payable.IsValid;
            result.Errors.AddRange(valuation.Errors);
            result.Errors.AddRange(payable.Errors);
            result.Preview.Add($"Valuation journal: Dr {inventoryAccount} / Cr {clearingAccount} {total}");
            result.Preview.Add($"AP journal: Dr {clearingAccount} / Cr {apAccount} {total}");
        }
        else
        {
            result.Preview.Add("No valuation journal will be posted for rejected goods.");
        }

        return result;
    }
}
