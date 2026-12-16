# YuktiraERP — Modules, MES & Screenshots

> Moved from the root README to keep the front page concise. No content was removed.

## Key Architectural Upgrades (v3.0.0)

### 1. Core Modular Infrastructure & Security
- **Topological DAG Module Loader**: `IYuktiraModule` contract with cycle detection and strict dependency ordering for external assemblies.
- **Automated Audit Trail & Interceptor**: `AuditingSaveChangesInterceptor` captures entity PKs, timestamps, actors, and field-level diffs with automated sanitization/redaction of sensitive credentials, tokens, and hashes.
- **RBAC & Segregation-of-Duties (SoD) Engine**: Hard Maker-Checker enforcement and automated toxic combination detection (`SOD-001` through `SOD-006`).
- **Dynamic Authorization Rules**: Multi-tiered approval thresholds and real-time budget exposure limits.
- **Transactional Outbox**: Atomic database persistence and background event dispatching (`OutboxBackgroundProcessor`).

### 2. Organization, Master Data & Multi-Tier UOM
- **Multi-Company & Multi-Branch Structure**: Independent currencies, tax registration numbers, and bin-enabled warehouses.
- **Multi-Hop UOM Conversion Engine**: Handles exact direct multipliers, reverse divisions, SKU-specific overrides, and transitive multi-hop paths (e.g. `PALLET` $\rightarrow$ `BOX` $\rightarrow$ `PCS`).
- **Configurable Numbering Series**: Formatted, thread-safe, zero-padded document numbering with fiscal year rollover.

### 3. Inventory Valuation & Batch Lifecycle (FEFO / FIFO)
- **Moving Average Valuation**: Real-time receipt cost recalculation:
  $$\text{NewAvg} = \frac{(\text{CurrentOnHand} \times \text{CurrentAvg}) + (\text{ReceiptQty} \times \text{ReceiptCost})}{\text{CurrentOnHand} + \text{ReceiptQty}}$$
- **FEFO / FIFO Batch Depletion**: Automated allocation prioritizing earliest-expiring active batches across warehouses.
- **Zero-Quantity Batch Auto-Hiding**: Depleted batches ($\text{Qty} \le 0$) are automatically flagged `IsHidden = true` to optimize allocation queries and eliminate UI noise.

### 4. Order-to-Cash (O2C) & Procure-to-Pay (P2P) Lineage
- **Full Document Flow Graph**: Immutable lineage (`common.document_references`) tracking predecessor/successor tuples from Quotation $\rightarrow$ Order $\rightarrow$ Delivery $\rightarrow$ Invoice, and Requisition $\rightarrow$ PO $\rightarrow$ Goods Receipt $\rightarrow$ AP Invoice.
- **Strict Document Immutability**: Posted documents disallow in-place updates; corrections are strictly performed via reversal documents.
- **3-Way Match & Pre-Posting Validation**: Real-time comparison of PO, Goods Receipt, and AP Invoice with configurable quantity and price tolerance thresholds, plus customer credit exposure checks.

### 5. Finance, Costing & Master Planning (MRP)
- **General Ledger Double-Entry Invariant**: Mathematically verified double-entry balance ($\sum \text{Debits} = \sum \text{Credits}$) on every posted journal voucher.
- **Fiscal Period Locking**: Multi-tier locking (`Open`, `SoftLocked` for adjustments, and `HardLocked` for permanent freeze) with period-end checklist tasks.
- **Foreign Exchange (FX) Revaluation**: Unrealized gain/loss calculation on foreign currency accounts based on date-effective closing rates.
- **Cost Center Budgets**: Real-time exposure tracking ($\text{ActualSpend} + \text{CommittedSpend}$) and variance reporting.
- **Recursive MRP Engine**: Automated net requirement calculation ($\text{Net} = \max(0, \text{Gross} - (\text{OnHand} + \text{ScheduledReceipts})))$ with multi-level BOM explosion and lead-time offsetting.
- **Dynamic OData Querying**: Composable filtering (`eq`, `neq`, `gt`, `gte`, `lt`, `lte`, `contains`, `startswith`), sorting, and paged results.

---


## MES (MESA-11 Shop-Floor Execution) — built into the suite

![Plugin Manager — Yuktira MES (MESA-11)](screenshots/plugins.png)

**Manufacturing Execution is part of YuktiraERP, not a separate system.** It ships as a first-class plugin under `src/plugins/YuktiraERP.Mes/` using `IPluginWebModule` in `YuktiraERP.PluginSdk`, runs in the same host, and bridges into Inventory (MM/WM), Costing (CO/FI) and Master Planning (PP/MRP). (Canonical name: **Yuktira MES**.)

Components:

- **`YuktiraERP.Mes.Core`** — Domain entities, ISO 22400/ISA-18.2/21 CFR Part 11 models, `OeeCalculator`, `SpcRuleEngine` (Western Electric rules 1–4, `Cp`/`Cpk`), and `ResourceStateEngine`.
- **`YuktiraERP.Mes.Infrastructure`** — `MesDbContext` (PostgreSQL schema `yuktira_mes` with `TenantSaveChangesInterceptor`), services for all 11 MESA-11 functions, `MesOutboxPublisherService`, and `MesErpPostingBridge`.
- **`YuktiraERP.Mes.Plugin`** — `YuktiraMesPlugin` (`MES01`–`MES07` menu & permissions, configurable settings), SignalR hub (`/hubs/mes`), and REST endpoints under `/api/v1/mes/{resources,scheduling,dispatch,documents,telemetry,labor,quality,process,maintenance,genealogy,performance,exceptions}`. Building this project automatically deploys the plugin DLLs into `YuktiraERP.Api`'s `plugins/` folder.
- **`YuktiraERP.Mes.Ingestion`** — Separate Worker Service with bounded `Channel<T>` backpressure and `mes_dead_letter` overflow handling.
- **`YuktiraERP.Mes.EdgeGateway`** — Plant-floor worker with `IProtocolDriver` abstractions (`OPC_UA`, `MODBUS_TCP`, `SIEMENS_S7`, `MQTT_SPARKPLUG_B`), `DeadbandFilter`, and 72-hour `EdgeStoreAndForwardBuffer`.
- **`YuktiraERP.Mes.Tests`** — xUnit test suite (`dotnet test src/plugins/YuktiraERP.Mes/YuktiraERP.Mes.Tests/YuktiraERP.Mes.Tests.csproj`).

For PostgreSQL 18 daily partitioning on `mes_tag_value_raw` and `mes_resource_state_log`, run `database/mes_schema_partitions.sql`.

---

## Screenshots

*All images below were captured from the running application (Web UI, port 5001) and are stored in [`docs/screenshots/`](screenshots/).*

### Dashboard

![Dashboard — KPI widgets and real-time activity feed](screenshots/dashboard.png)

![Dashboard — global module search](screenshots/dashboard-search.png)

Multi-widget KPI dashboard: open POs, pending approvals, monthly revenue (chart), stock overview, quality alerts, production status. Role-based widget visibility. System widgets pre-seeded (OPEN_PO, PENDING_APPROVALS, MONTHLY_REVENUE, STOCK_OVERVIEW, QUALITY_ALERTS, PRODUCTION_STATUS).

### Module Screens

**Materials Management (MM)** — material master, MRP views, stock & valuation

![Materials Management](screenshots/materials-management.png)

**Sales & Distribution (SD)** — sales orders, deliveries, billing

![Sales & Distribution](screenshots/sales-distribution.png)

**Warehouse Management (WM)** — bins, transfers, putaway & picking

![Warehouse Management](screenshots/warehouse-management.png)

**Production Planning (PP)** — production orders, routing, capacity

![Production Planning](screenshots/production-planning.png)

**Quality Management (QM)** — inspection lots, results, usage decision

![Quality Management](screenshots/quality-management.png)

**Plant Maintenance (PM)** — maintenance orders, plans, notifications

![Plant Maintenance](screenshots/plant-maintenance.png)

**Controlling (CO)** — cost elements, profit centers, internal orders

![Controlling](screenshots/controlling.png)

**Human Resources (HR)** — employee master, org, attendance, payroll

![Human Resources](screenshots/human-resources.png)

**AI & Machine Learning Suite** — vision inspection gate with anomaly scoring

![AI & Machine Learning Suite](screenshots/ai-ml-vision-inspection.png)

**Customer Complaint & Return Order (CRRETURN)** — complaints, returns, quality & financial tabs

![Customer Complaint & Return Order](screenshots/customer-complaint-return.png)

**RF Scanner Menu (RFSCAN)** — handheld session menu, scan & task queues

![RF Scanner Menu](screenshots/rf-scanner.png)

**Wave Pick Management (WAVEPK)** — wave creation, release, pick assignment

![Wave Pick Management](screenshots/wave-pick-management.png)

**SOX Compliance Administration (SOXADM)** — SoD duties, assignments, violations, audit trail

![SOX Compliance Administration](screenshots/sox-compliance.png)

**Administration** — users, roles, tenants, plugins, system config, dynamic dashboard & workflow designer tiles

![Administration](screenshots/administration.png)

### Workflow Designer
BPMN-style node editor with Start → Approval → Task → Decision → Email → End pipeline. Node types: START, TASK, APPROVAL, DECISION, TIMER, API_CALL, EMAIL, SMS, CONDITION, END. Conditional edges with expression evaluation. DB-backed persistence via `yuktira_workflow` schema.

### MRP Screen
Material requirements planning grid: BOM explosion across finished goods → sub-assemblies → raw materials. Shortage alerts, planned orders, safety stock calculation, capacity load view. Single-click convert planned orders to production/release POs.

**MRP Event Monitor** — event-driven MRP (v2.3.0): publish material events, inspect the live event stream, pending/processed counters, and trigger MRP runs.

![MRP Event Monitor](screenshots/mrp-event-monitor.png)

### Plugin Marketplace
Plugin registry with per-tenant enable/disable. Currently ships with AdvancedQC (SPC charts, control charts, auto COA), DairyExtension (milk collection, fat/SNF testing, procurement), ExtraReports (profitability, variance, executive summary). API endpoints: `GET /api/v1/plugins`, `POST /api/v1/plugins/{code}/install`.

![Plugin registry](screenshots/plugins.png)

### Transaction Code Sidebar
172 SAP-style codes (MM01, VA01, FB50, MIRO, PS01, PM01, etc.) organized by module with search, favorites, and role-based visibility. Enter-key triggers direct API execution fallback when debounced search results aren't ready. Includes the PS/PM module codes (PS01–PS04, PM01–PM04). All creation forms now use standardized transaction codes: MM01 (material), ME11 (vendor), ME21N (PO), VA01 (SO), VD01 (customer), QA01 (inspection lot), QA32 (results), CO01 (production order), FB60 (AP), FB70 (AR), ABZN (asset), LS01 (storage location).

### Module Registry & Sidebar
The dashboard and sidebar are driven by a central **module catalog** (`ModuleCatalog`, registered as a singleton in `Infrastructure`): **36 modules** (MM, SD, WM, PP, MES, QM, PM, CR, RF, WV, VS, FI, CO, UJ, TX, CN, HR, CRM, PS, LIMS, BI, AI, PD, SX, WF, APP, NOT, TCD, TCG, AUD, ADM, CST, INT, EDI, PLG, ME) grouped into Operations / Finance / People / Projects & Labs / Analytics / Compliance / System with per-module icons and category colors. Modules resolve from routes and transaction codes derive module + SAP-style group (MasterData / Transactions / Process / Reports / Configuration / Administration / Analytics / Utilities) from the catalog — e.g. MM01=MasterData, MIGO=Transactions, MD01=Process, MB52=Reports, BI01=Configuration, SU01=Administration.

### Full CRUD Pages
Every entity has a full Web UI CRUD set — **List** (searchable table with View/Edit/Delete), **Display** (read-only detail), **Edit** (pre-filled form), and **Create** — wired together with redirects after save. 32 entity types previously limited to Create-only now have complete List/Edit/Display pages (GRN, Invoice Verification, PR, SD Billing/Delivery/Inquiry/Quotation, PP Plan/Routing/WorkCenter, QM InspectionResult/UsageDecision, WM Bin, FI FixedAsset/Ledger, CO CostElement/ProfitCenter/InternalOrder, HR Appraisal/Attendance/Leave/Payroll, CRM Campaign/Contact/ServiceTicket, LIMS Instrument/Specification/TestResult, PS ProjTask/Timesheet, PM Order/Plan).

### Yuktira Enterprise Creation Forms
All 12 creation forms across MM, SD, QM, PP, FI, and WM modules upgraded to enterprise-grade tabbed layouts with standardized fields:

| Module | Form | Tabs | Key SAP Fields |
|--------|------|------|---------------|
| **MM** | Material (MM01) | Basic Data, Purchasing, Accounting, Plant & Inventory | ROH/FERT/HALB types, 20+ UOM options, valuation class, price control (S/V), safety stock, reorder point, min order qty, GL account |
| **MM** | Vendor (FK01) | General Data, Purchasing, Accounting & Payment | Purchasing org, reconciliation account, incoterms (FOB/CIF/EXW/DDP), payment method, dunning procedure, quality rating |
| **MM** | Purchase Order (ME21N) | Header, Line Items (auto-calc), Delivery & Terms | Tax code, G/L account, delivery priority, line item discount %, auto-calculated totals |
| **SD** | Sales Order (VA01) | Sold-To/Header, Items (line-item table), Organization | Sales org, distribution channel, division, ship-to/bill-to, incoterms, line items with auto-calc |
| **SD** | Customer (XD01) | General Data, Sales Area, Financial | Sales org, dist channel, division, credit limit, reconciliation account, credit rating, dunning level |
| **QM** | Inspection Lot (QA01) | Lot Data, Inspection Parameters, Sample & Decision | Inspection type 01–09, batch number, plant, sample size, inspection plan ID, assigned inspector, stock proposal |
| **QM** | Inspection Result (QA32) | Lot Reference, Measurement Results, Defect & Disposition | Measured value, specification, tolerance range, unit selection, defect code, root cause, disposition |
| **PP** | Production Order (CO01) | Order Header, Materials & BOM, Scheduling & Capacity | BOM/routing reference, work center, cost estimate, scheduling type, yield %, scrap qty |
| **FI** | Accounts Payable (FB60) | Invoice Header, Accounting, Payment Terms | G/L account, cost center, tax code, payment method, dunning level |
| **FI** | Accounts Receivable (FB70) | Invoice Header, Accounting, Payment Terms | Profit center, tax code, payment method, dunning level |
| **FI** | Fixed Asset (AS01) | General Data, Depreciation, Valuation | Depreciation method (SLM/WDV/DDB/SYD/UOP), useful life, salvage value, net book value |
| **WM** | Storage Location (OX09) | General Data, Capacity & Layout, Settings | Storage strategy (FIFO/LIFO/FEFO), putaway strategy, batch/serial/QI flags |

**Form Infrastructure:**
- `enterprise-form.css` — Multi-tab form component with SAP-style org banner, section groups, line items table, totals bar, theme overrides (futuristic/minimal/classical)
- `enterprise-form.js` — Tab switching, add/remove line items with auto-reindex, auto-calc totals (qty × unit price − discount)
- `_ModuleLayout.cshtml` — Universal module layout with KPI cards, tabbed data grid, pagination
- All forms include SOX audit trail notice in footer

### Print / Save-as-PDF
Every page (module Index, List, Display, Dashboard, transactions) shows a **Print** button in the top bar (or press `Ctrl+P`). It expands horizontally-scrolled tables and opens the browser print dialog with a dedicated print stylesheet — the sidebar, top bar, and action buttons are hidden, tables render with clean borders, and rows avoid page breaks. From the dialog you can print directly or choose **"Save as PDF"** (available in every modern browser), giving a clean paper-friendly copy of any module screen.

---

## Mobile & Tablet

The Web UI is fully responsive (Bootstrap 5.3 + custom breakpoints) and can be used on phones and tablets from the same browser session.

### Access from a device
1. Ensure the device is on the same network as the server.
2. Open `http://<server-ip>:5001` (ensure your server firewall allows inbound TCP traffic on port `5001` on your private network).
3. Login normally with client `1000` and `superadmin` / `yuktira123`.

### Responsive behavior
- **≤ 992px (tablets / small laptops)**: the icon sidebar becomes an off-canvas drawer. Use the hamburger button (☰) in the top bar to open it; the drawer slides in with a dimmed backdrop, tap anywhere outside or press `Esc` to close. Labels are always visible inside the drawer.
- **≤ 768px (phones)**: tiles collapse to a 2-column grid, KPI cards to 2 columns, and data tables become horizontally scrollable (swipe left/right) instead of squishing — tap targets (buttons, nav items) are enlarged for touch.
- **≤ 480px (small phones)**: tiles go single-column, tile icons move inline, the global search box shrinks, and form inputs use the native font-size (16px) to prevent iOS zoom-on-focus.
- **Dashboard**: module tiles, pinned favorites, recently-used shortcuts, and KPI cards all reflow down to a single column.

---


## Module Overview

### MM — Materials Management
Entities: MaterialMaster, Vendor, PurchaseRequisition, PurchaseOrder, GoodsReceipt, Stock, InvoiceVerification. Full GRN-to-invoice lifecycle. Stock valuation, batch/serial tracking, reorder point calculation. Transaction codes: MM01 (create material), ME21N (create PO), MIRO (invoice receipt).

### SD — Sales & Distribution
Entities: Customer, SalesInquiry, SalesQuotation, SalesOrder, Delivery, BillingDocument. Inquiry → Quote → Order → Delivery → Billing pipeline. Credit limit checks, item-level status tracking. Transaction codes: VA01 (create SO), VF01 (billing), VL01N (delivery).

### PP — Production Planning
Entities: WorkCenter, BOM, Routing, PlannedOrder, ProductionOrder, ProductionConfirmation. Multi-level BOM explosion, routing with setup/run/teardown times, capacity leveling. Transaction codes: CS01 (create BOM), CO01 (release production order), CO11N (confirmation).

### QM — Quality Management
Entities: InspectionPlan, InspectionLot, InspectionResult, UsageDecision. Incoming/in-process/final inspection. Plan-characteristic structure (quantitative/qualitative/visual). Usage decisions (accept/reject/scrap/rework). Transaction codes: QE01 (create inspection lot), QA01 (usage decision).

### WM — Warehouse Management
Entities: StorageLocation, WarehouseTransfer. Bin-level stock tracking, inter-bin transfers, storage location management.

### FI — Finance & Accounting
Entities: Account, JournalEntry, AP/AR entries, FixedAsset. Double-entry journal posting, trial balance, P&L, balance sheet. Accounts payable/receivable aging. Fixed asset depreciation. Transaction codes: FB50 (journal entry), F-02 (GL posting).

### CO — Controlling
Entities: CostCenter, CostElement, ProfitCenter, InternalOrder. Cost center accounting, internal order budgeting, profit center reporting.

### HR — Human Resources
Entities: Employee, LeaveRequest, PayrollEntry, Attendance, Appraisal. Employee master, leave management, payroll (PF/ESI/PT/TDS), attendance tracking, performance appraisal.

### CRM — Customer Relationship
Entities: Lead, Opportunity, Contact, Campaign, ServiceTicket. Lead-to-opportunity pipeline, campaign management, service ticket tracking.

### PS — Project System
Entities: Project, ProjectTask, TimesheetEntry. Project budgeting, task planning, timesheet capture.

### PM — Plant Maintenance
Entities: Equipment, MaintenancePlan, MaintenanceOrder. Equipment master, preventive maintenance scheduling, maintenance order execution.

### LIMS — Laboratory Information Management
Entities: Sample, TestResult, Specification, Instrument. Sample tracking, test result recording, specification management, instrument calibration scheduling.

### BI — Business Intelligence
Entities: BIReport, Dashboard, KpiSnapshot. KPI/chart/table/list widgets, role-based dashboard visibility, system widget presets. Formula-driven KPI engine (MonthlyRevenue, OpenPOs, StockTurnover, etc.) with snapshot history. Full report CRUD with chart type selection and query execution. Dashboard layout editor with widget configuration.

### Workflow
Entities: WorkflowDefinition, WorkflowNode, WorkflowEdge, WorkflowInstance, WorkflowHistory. BPMN-style designer, multi-step approval, conditional branching, email notifications, full execution history. **Backend enhancements:** node validation rules (START/END/DECISION topology), expression evaluator (comparison/logical/parentheses), TIMER node scheduler with `System.Threading.Timer`, API_CALL node HTTP client with `{{variable}}` substitution, workflow simulation mode that walks START→END tracing decisions and timing.

### AI Engine
9 forecasting models — 5 original (Moving Average, Weighted MA, Exponential Smoothing, Linear Regression, Seasonal Decomposition) + 4 advanced (Holt-Winters triple exponential smoothing, ARIMA with differencing + AR + MA components, anomaly detection via ZScore/IQR/MovingAverageDeviation, accuracy dashboard with MAPE/MAE/RMSE/R² metrics). Demand prediction from real sales/production data. Safety stock calculation with service level Z-scores. Stock alert generation.

### AI Vision Inspection (ZQM-V01/V02/V03)
Full-stack AI-powered visual quality inspection system integrated with QM module. **Backend:** `VisionInspectionController` (API) — single image inspect, batch inspect (up to 200 MB), model training, model evaluation, defect type/severity enums, inspection history via NC service. `NlQueryController` (API) — natural language to SQL translation, entity type suggestions, auto-complete. **Interfaces:** `IQualityVisionInspectionEngine` (InspectImageAsync, InspectBatchAsync, TrainModelAsync, EvaluateModelAsync), `INaturalLanguageQueryEngine` (ExecuteQueryAsync, GetSuggestionsAsync). **Defect detection:** scratch, dent, discoloration, crack, contamination — severity classified as Critical/High/Medium/Low with confidence scoring. **Automated NC creation:** failed inspections auto-generate non-conformance records via `IZqmNonConformanceService`. **Web UI (6 pages):**

| Page | TCode | Description |
|------|-------|-------------|
| AI/Index | — | Dashboard hub: 4 KPIs (inspections today, models trained, NL queries, detection accuracy), 3-tab layout (Vision/NL Query/Predictive Analytics), quick-launch cards |
| AI/Vision/Inspect | ZQM-V01 | Single image inspection: file upload + material/plant/lot params → verdict (PASS/FAIL), confidence %, severity badge, defect type, defect region overlays, auto-NC creation |
| AI/Vision/BatchInspection | ZQM-V02 | Multi-image batch inspection: upload multiple images → pass/fail summary, severity breakdown (Critical/High/Medium/Low counts), per-image result grid |
| AI/Vision/ModelTraining | ZQM-V03 | Custom model training: upload labeled images, configure epochs/learning rate/validation split/defect label → training results (accuracy, precision, recall, F1). Model evaluation tab with confusion matrix |
| AI/Vision/History | — | Historical inspection results: defect trends, NC generation records, filterable by date/material/plant |
| AI/NLQuery/Index | — | NL2SQL engine: plain English textarea → translated SQL display + result table with column headers, row count, execution time. Pre-built query suggestions (defects by plant, stock overview, open POs, overdue deliveries) |

### MRP Engine
Multi-level BOM explosion, gross/net requirement calculation, shortage detection, planned order generation, capacity load calculation, safety stock monitoring. **Extensions:** multi-plant planning scoped to PlantEntity, vendor lead-time integration adjusting order dates from VendorLeadTimeEntity, production capacity leveling with overtime/shift suggestions, MRP run history recording (run_type, materials_processed, duration_ms), SAP-style exception messages (STOCK_SHORTAGE, NO_VENDOR, LONG_LEAD_TIME).

### Module Linkage Matrix

Modes: **SYNC** = interface call, **TXN** = same database transaction, **EVENT** = canonical outbox. Status: EXISTS / PARTIAL / MISSING.

| Link | Mode | Status | Where |
|------|------|--------|-------|
| PR → PO | EVENT | PARTIAL | `PrPoConversionService` |
| PO approval | SYNC | EXISTS | `ApprovalService` (maker-checker) |
| GRN → movement + valuation journal | TXN | PARTIAL | `StockLedgerService` (movement side done; journal same-TXN pending) |
| GRN → QM auto inspection lot | EVENT | PARTIAL | `QmIntegrationHandlers`, `AutoInspectionPlanGenerator` |
| GRN → WM putaway | EVENT | MISSING | — |
| AP invoice 3-way match | SYNC | EXISTS | `ThreeWayMatchService` |
| AP invoice → AP journal | TXN | PARTIAL | `FinanceController` |
| Payment run / landed cost → journal | TXN | EXISTS | `FinanceController` (F110, landed cost) |
| Credit check (OVA8) | SYNC | EXISTS | `FinanceController` credit-check |
| Delivery → WM pick task | EVENT | PARTIAL | RF/wave services |
| Goods issue → movement + COGS | TXN | PARTIAL | `InventoryMovementService` |
| Billing → AR/revenue/tax via VKOA | TXN | EXISTS | `SalesBillingService` + `AccountDeterminationService` |
| Dunning (F150) | EVENT | EXISTS | `FinanceController` dunning |
| Returns CR-01..08 | EVENT | EXISTS | `CustomerComplaintReturnService` |
| MRP reads movements/demand | SYNC | PARTIAL | `MrpService` |
| Planned order → PR/PO | EVENT | PARTIAL | MRP planned orders |
| Order release → component reservation | SYNC | PARTIAL | `ProductionOrderService` |
| Confirmation → consumption/receipt/cost | TXN | MISSING | `OrderConfirmationEntity` exists, posting not wired |
| Output → QM auto lot | EVENT | PARTIAL | QM event handlers |
| Usage decision → stock 321/322 | TXN | EXISTS | `InspectionResultService` (UD reversal engine) |
| Reject → scrap/rework order | EVENT | PARTIAL | QM notification |
| LIMS sample → QM lot | SYNC | PARTIAL | LIMS/QM services |
| PM order → spares issue + CO settlement | TXN | PARTIAL | PM/CO controllers |
| PS timesheet → HR/CO | TXN | PARTIAL | PS/HR pages |
| Payroll → FI/CO journal | TXN | PARTIAL | `PayrollService` |
| Any module → audit / notifications | TXN / EVENT | EXISTS | `AuditService`, `NotificationService` |

### Event Catalog

Canonical transport is the transactional outbox (`outbox.messages` + `OutboxBackgroundProcessor`); secondary buses subscribe via adapters.

| Event | Producer | Consumers | Idempotency key |
|-------|----------|-----------|-----------------|
| `GoodsReceiptInspectionRequestedEvent` | MM goods receipt | QM lot creation | document + line |
| `ProductionOrderReleasedEvent` | PP | QM, MRP | production order id |
| `ProductionOutputInspectionRequestedEvent` | PP confirmation | QM lot creation | document + line |
| `OutboundDeliveryInspectionRequestedEvent` | SD delivery | QM lot creation | delivery + line |
| `UsageDecisionPostedEvent` | QM usage decision | MM stock (321/322), FI posting | lot id |
| `QualityDefectDetectedEvent` | QM | PP (block/rework) | lot id + defect id |
| `JournalPosted` / `JournalBatchPosted` | FI | Financial event stream, columnar cache | journal document number |
| `integration.queue.enqueue` | any | Integration queue adapter | outbox message id (`SourceOutboxMessageId`) |

### Enterprise Features (v1.0.0)

**Customer Complaint & Return (SD-QM-MM-FI):** 8-step cross-functional workflow: CR-01 (Complaint Order) → CR-02 (QM Notification) → CR-03 (Return Delivery) → CR-04 (QM Inspection) → CR-05 (Usage Decision) → CR-06 (Credit Memo) → CR-07 (Supplier Claim) → CR-08 (Debit Memo). 7 entities, 7 TCode layouts (CRRETURN, CRINSPECT, CRUDPOST, CRCREDIT, CRSUPPLY, CRSRET, CRDEBIT).

**Universal Journal (FI+CO):** SAP ACDOCA equivalent — merged FI and CO into single ledger. Single journal entry with both debit/credit and cost allocation.

**SOX Compliance:** Immutable audit trail with SHA-256 hash chain (PreviousHash/CurrentHash). Duty assignments, violation tracking, segregation of duties enforcement.

**RF Warehouse Framework:** Mobile RF scanner menu (RFSCAN), pick tasks (RFPICK), count tasks. Real-time SignalR updates for warehouse operations.

**Wave Pick & Velocity Slotting:** Wave creation with line allocation (WAVEPK). ABCD velocity classification with automatic bin assignment (VSLOTT). Bin master with capacity tracking.

**PP/DS Finite Scheduling:** Capacity-constrained scheduling with load leveling (PPDS). FiniteSchedule, CapacityLoad, MaterialAvailability entities.

**Event-Driven MRP:** Real-time material requirement triggers (MRPEVT). MrpEvent, MrpEventStream, MrpPlanningRun, MrpEventSubscription entities.

**Multi-Entity Consolidation:** Consolidation groups, inter-company transactions, elimination entries, currency translation (CONSOL).

**Localization Tax Engine:** Country-specific tax configs, withholding tax, tax return filing (TAXRET).

**AI Document OCR:** Base64 document processing with confidence scoring (AIOCR).

**Real-Time Dashboard:** SignalR hub at `/hubs/dashboard` with live KPI push, stock change alerts, order updates, production status, quality alerts, SOX violation notifications, anomaly detection. Auto-refresh every 30 seconds.

**GraphQL API:** HotChocolate 15 endpoint at `/api/graphql` with 16 entity types, filtering, sorting, projections. Dashboard aggregation query with KPIs across all modules.

### Data Sync Engine (v2.1.0)

**Module Master Data Sync:** Dynamic template generation, bulk upload, validation, and transactional UPSERT for any of 51 module entities.

| Component | Description |
|-----------|-------------|
| **Template Generator** | ClosedXML-based `.xlsx` with navy headers, red required flags, dropdown validation, instruction + schema sheets |
| **Bulk Parser** | Parses uploaded xlsx, validates row-level (required fields, types, business keys, FK references) |
| **Transactional Sync** | `IDbContextTransaction(Serializable)` — UPSERT by business key with full rollback on failure |
| **Domain Event Audit** | Successful syncs append `DataSync.Completed` events for full auditability |

**Supported Modules (51):** MM Material Master, MM Vendor, SD Customer, SD Sales Order, FI Accounts, CO Cost Centers, PP Production, QM Inspection, WM Storage, HR Employee, LIMS Samples, PM Equipment, CRM Leads, PS Projects, BI Reports, Admin Tenants/Users, and more.

### Security Import & Role Management Engine (v2.2.0)

**Role Matrix & T-Code Registry Ingestion:** Parse enterprise spreadsheet structures containing Master Role Lists (Module, Sub Process, Apps/T-Codes, App Description, Master Role, Catalog, Space) and Composite/Derived Role Hierarchies (Module, Composite Role, Derived/Single Role, Master Role). Dynamic T-Code registry with 512+ codes mapped to controller routes. RBAC seeding engine building Composite Role → Derived Role → Master Role → T-Code permission hierarchy. Multi-tenant isolated imports scoped to active TenantId.

| Entity | Schema | Description |
|--------|--------|-------------|
| `MasterRoleEntity` | `yuktira_sys` | Individual master roles with Module, SubProcess, Catalog, Space |
| `CompositeRoleEntity` | `yuktira_sys` | Aggregated composite roles grouping multiple derived roles |
| `DerivedRoleEntity` | `yuktira_sys` | Intermediate roles linking composite to master roles |
| `RoleTCodeAssignmentEntity` | `yuktira_sys` | Role→TCode permission mappings (RoleType: Composite/Derived/Master) |
| `SecurityImportBatchEntity` | `yuktira_sys` | Import batch tracking with row counts, status, error logs |
| `UserRoleAssignmentEntity` | `yuktira_sys` | User→CompositeRole assignments with permission propagation |

**API Endpoints (`api/v1/security/*`):**
```bash
POST /api/v1/security/import/master-roles      # Import master role list from spreadsheet rows
POST /api/v1/security/import/composite-roles   # Import composite→derived→master hierarchy
POST /api/v1/security/import/full-matrix       # Full role matrix import (both sheets)
GET  /api/v1/security/roles/master             # Query master roles (filter: module)
GET  /api/v1/security/roles/composite          # Query composite roles (filter: module)
GET  /api/v1/security/roles/hierarchy          # Full hierarchy: Composite→Derived→Master→TCodes
POST /api/v1/security/roles/assign             # Assign composite role to user (propagates permissions)
GET  /api/v1/security/roles/user/{userId}      # Get user's role assignments
GET  /api/v1/security/roles/{roleId}/tcodes    # Get T-Code permissions for a role
GET  /api/v1/security/stats                    # Role count + T-Code count
```

### Dynamic Master Data Template Generator (v2.2.0)

**EF Core Metadata-Driven Templates:** `IModuleTemplateService` reads `DbContext.Model.FindEntityType()` to determine database constraints and generates 3-sheet Excel workbooks via ClosedXML.

| Sheet | Content |
|-------|---------|
| **Instructions** | Formatting guidelines (dates YYYY-MM-DD, decimal formats, string length limits), Dark Navy header |
| **Schema** | Column names, data types, required flags, max lengths, allowed values, FK lookup sources |
| **Data** | Dark Navy `#1F497D` background headers, white bold text, RED text for required/non-nullable columns, auto-sized columns, DataValidation dropdowns for FK fields (Plant, Status, Type, UOM, Currency, Valuation Class, Storage Location) |

### Data Sync v2 API (v2.2.0)

**Enhanced Atomic Bulk Import:** Transactional upload pipeline at `api/v2/data-sync/*` with dry-run validation, session management, and full rollback.

```bash
GET  /api/v2/data-sync/modules                 # List modules with column counts
GET  /api/v2/data-sync/metadata/{module}       # Entity metadata with FK relations
GET  /api/v2/data-sync/template/{module}       # Download enhanced template
POST /api/v2/data-sync/upload/{module}         # Parse xlsx → dry-run validation → session token
POST /api/v2/data-sync/sync                    # Atomic commit (full rollback on failure)
POST /api/v2/data-sync/validate                # Manual row validation
GET  /api/v2/data-sync/history                 # Recent sync batch history
```

**API Endpoints (v1):**
```bash
GET  /api/v1/data-sync/modules              # List all 51 syncable modules
GET  /api/v1/data-sync/metadata/{module}    # Dynamic entity schema via EF Core reflection
GET  /api/v1/data-sync/template/{module}    # Download .xlsx template
POST /api/v1/data-sync/upload/{module}      # Upload + validate .xlsx (multipart)
POST /api/v1/data-sync/sync                 # Execute transactional UPSERT
```

**Web UI:** 3-step wizard at `/Admin/DataSync` — Select Module → Upload & Validate → Review & Sync

### Autonomous Operations & Process Industry Platform (v2.3.0)

Four-pillar release: autonomous self-healing + NL2SQL, a real-time financial event stream with columnar analytics, a dynamic UX/offline platform, and a process-industry quality & engineering engine. Migration pipeline repaired end-to-end. **369 tests green.**

#### Pillar 1 — Autonomous Operations

| Component | Route | Description |
|-----------|-------|-------------|
| **Self-Healing Reconciliation** | `api/self-healing` | `POST /run` executes the reconciliation chain — hash-chained (SHA-256 sequence) verification of stock, ledger, and workflow invariants with remediation actions; `GET /status` reports chain sequence, last run, and discovered inconsistencies |
| **NL2SQL Query Engine** | `api/ai/nl2sql` | `POST /query` translates plain-English questions into validated, entity-whitelisted SQL and returns rows + the executed SQL; `POST /draft` returns SQL without executing; `GET /intents` lists supported intent/entity combinations |

```bash
curl -X POST http://localhost:5000/api/self-healing/run -H "Authorization: Bearer <token>"

curl -X POST http://localhost:5000/api/ai/nl2sql/query -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"query":"Show critical inspection lots from plant 1000"}'
```

#### Pillar 2 — Real-Time Financial Event Stream & Event-Driven MRP

Channel-backed financial event bus with guaranteed processing, dead-lettering, and columnar analytics (DuckDB + Parquet).

| Endpoint | Description |
|----------|-------------|
| `POST api/fi/event-stream/journal-event` | Ingest a `JournalPosted` event → validated and applied to the ledger, or dead-lettered with reason |
| `GET api/fi/event-stream/outbox` | Pending/failed events; `POST stream/{id}/replay` reprocesses |
| `GET api/fi/event-stream/stats` | Throughput, applied/failed counts, lag |
| `POST api/fi/event-stream/columnar/query` | Columnar SQL over the journal cache (DuckDB) |
| `POST api/fi/event-stream/parquet/query` | SQL over exported Parquet files |
| `POST api/fi/event-stream/columnar/export` | Parquet export → `data/parquet/*.parquet` |
| `GET api/fi/event-stream/columnar/status` | Cache freshness / row counts |

**Event-Driven MRP** (`api/mrp/event-engine`): `GET /status`, `GET /proposals`, `POST /simulate` — stock and ledger events flow through `MrpBusBridge` into the MRP engine, producing shortage/reschedule proposals without a batch run.

#### Pillar 3 — Dynamic UX & Offline Platform

- **Dynamic Dashboard** — `/Dashboard/DynamicCanvas`: drag-to-configure live KPI widgets rendered from server-side widget configuration (rearrange without redeploy).
- **Workflow Designer** — `/Admin/WorkflowDesigner`: full BPMN palette (start/end/task/gateway/timer nodes) plus an **Approval Thresholds** tab. `api/workflow-design`: `definitions` CRUD, `definitions/{id}/validate`, `definitions/{id}/publish`, `thresholds` CRUD + `thresholds/preview`.
- **Admin home** — two new cards: Dynamic Dashboard (`bi-palette`), Workflow Designer (`bi-kanban`).
- **PWA offline** — `/sw.js` service worker (app-shell cache + navigation fallback) re-enabled in `_Layout`, plus `wwwroot/js/pwa-sync.js`: mutations queue while offline and replay on reconnect (`window.YuktiraPwa`).

#### Pillar 4 — Process Industry Engine

| Feature | Route | Highlights |
|---------|-------|------------|
| **Vision Quality Gate** | `api/qm/vision-gate` | `POST /frame` (base64) or `POST /frame/upload` (multipart) → defect classification with PASS/grade verdict; `GET /results` history |
| **SPC Live Control** | `api/qm/spc` | `GET /filters`, `GET /analysis`, `POST /live` — control charts with Cp/Cpk process capability on live measurements |
| **Mass Balance** | `api/pp/mass-balance` | `POST /calculate` input/output/loss reconciliation per production order; `GET /order/{id}`, `GET /recent`, `POST /order/{id}/recalculate` |
| **ESG Emissions** | `api/esg/emissions` | GHG ledger — `GET /summary`, `GET/POST /factors` (seeded energy/freight factors), `GET /ledger`, `POST /recompute` |

Configuration sections added to `appsettings.json` (API + Web): `SelfHealing`, `Nl2Sql`, `VisionQm`, `FinancialEventStream`, `EventDrivenMrp`, `ColumnarCache`, `MassBalance`, `Emissions` (`MonthlyEnergyKwh`, `DefaultFreightDistanceKm`).

#### Migration Pipeline Repair

`DataSeeder` previously created the `Migrations` tracking table but never recorded or applied scripts (silent abort on first failure). It now executes each pending script via raw `DbCommand` (bypassing EF `ExecuteSqlRaw` composite-format parsing of `{}` literals), resets `search_path` per script, detaches and logs failures as warnings, and records successes — 30 scripts applied and tracked, including `051_next_gen_pillars.sql` (pillar DDL + emission-factor seeds). Nine pre-1.0 scripts (001–021, abandoned schema conventions) remain permanently skipped and are superseded by the EF Core model.

---

