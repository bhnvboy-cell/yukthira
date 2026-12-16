# Phase 5 — Sales, Pricing & Procurement

## Implemented Capabilities

1. **Pricing Simulation & Rebates**:
   - Condition-chain pricing simulation (`PR00` base, `K004` quantity scale discount, `KF00` freight, `MWST` tax, `BO01` rebate accrual) with step-by-step trace (`POST /api/v1/commercial/pricing/simulate`).
   - Rebate agreements (`RebateAgreementEntity`) with accrual and settlement (`POST /api/v1/commercial/rebates/{id}/accrue`).
2. **ATP & Product Allocation**:
   - Available-to-Promise (`OnHand - Reserved`) combined with `ProductAllocationRuleEntity` customer-group quotas and automatic confirmed/backorder split (`POST /api/v1/commercial/atp/check`).
3. **Sales Extras & CPQ**:
   - `SalesContractScheduleEntity` supporting Drop-Ship, Third-Party, Consignment, Returnable Packaging, Scheduling Agreements, and CPQ quote configuration JSON (`POST /api/v1/commercial/sales-schedules`).
4. **Procurement Suite & Supplier Portal**:
   - RFx sourcing (`ProcurementRfxEntity`, `ProcurementBidEntity`) with weighted bid scoring (50% price, 30% quality, 20% lead time) and award (`POST /api/v1/commercial/procurement/rfx/{id}/award`).
   - Value/quantity contracts with cXML/OCI punch-out URL metadata (`ProcurementContractEntity`), spend analytics (`GET /api/v1/commercial/procurement/spend-analytics`), supplier evaluation & auto-blocking (`POST /api/v1/commercial/vendors/evaluate`), and duplicate vendor detection (`GET /api/v1/commercial/vendors/duplicates`).
   - Limited-scope **Supplier Portal API** (`/api/v1/supplier-portal/purchase-orders`, `/asn`, `/invoices`, `/payments`).

## Known Limitations
- Punch-out catalog integration stores external cXML/OCI endpoint URLs; live external cXML PunchOutSetupRequest/OrderMessage HTTP exchanges require configuring tenant-specific partner endpoints.
- Supplier Portal currently provides REST API endpoints; a dedicated external supplier Razor/SPA frontend can consume `/api/v1/supplier-portal/*` directly.
