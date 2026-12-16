# YuktiraERP — Detailed Architecture, Deployment & Monitoring

> Moved from the root README. See also [architecture.md](architecture.md) and [ha-dr.md](ha-dr.md).

## Structure

```
├── src/
│   ├── YuktiraERP.Core/            Domain models, interfaces, DTOs
│   ├── YuktiraERP.Infrastructure/  EF Core, services, multi-tenant, SignalR hub
│   ├── YuktiraERP.Api/            REST API (port 5000), middleware, SignalR
│   ├── YuktiraERP.Web/            Web UI (port 5001)
│   │   ├── Pages/Admin/          DataSync, Users, Tenants, Plugins, SystemConfig, PositionAuthority, Firefighter, SetupWizard, MigrationCockpit, CustomFields, TransportWorkbench
│   │   ├── Pages/Approval/       Pending (Next Approver & Assign), Delegations (Out-of-Office Substitutes)
│   │   ├── Pages/MM/             Materials, PO/PR/GRN, P2PSlice (End-to-End Workbench), Kiosk (GS1-128 Barcode)
│   │   ├── Pages/BI/             Dashboards, JournalAnalytics (Live SQL KPIs & Top Accounts)
│   │   └── Pages/Transactions/   DocumentFlow (Lineage & Change History Audit Trail)
│   ├── YuktiraERP.Tests/          xUnit unit/integration tests
│   ├── YuktiraERP.WorkflowEngine/  BPMN workflow runtime (legacy in-memory)
│   ├── YuktiraERP.AIEngine/        ML forecasting (MA, WMA, ES, LR, Seasonal, HW, ARIMA)
│   ├── YuktiraERP.ExportEngine/    XLSX/CSV/PDF/HTML export — 9 templates
│   ├── YuktiraERP.PluginSdk/       Plugin SDK — interfaces, assembly loader, 5 hook types (incl. IPluginWebModule), hot reload, sandboxing
│   └── plugins/                    Plugins: AdvancedQC, DairyExtension, ExtraReports, and YuktiraERP.Mes/ (MESA-11 Shop-Floor Execution)
├── database/
│   ├── mes_schema_partitions.sql   PostgreSQL 18 yuktira_mes schema & daily partitioning setup
│   ├── scripts/                    SQL migration scripts (001–104, applied in filename order)
│   └── backup/                     Disaster recovery runbook
├── scripts/                        Docker, deploy, build scripts
├── apache-config/                  Reverse proxy config
└── docs/
    ├── architecture.md             Architecture overview
    ├── api-reference.md            REST API reference
    ├── user-guide.md               Full user guide
    ├── plugin-development.md       Plugin SDK & hooks guide
    └── screenshots/                Application screenshots (PNG)
```

---


## Architecture

### High-Level Overview

```
┌─────────────────────────────────────────────────────────┐
│                     Client Layer                         │
│  ┌──────────┐  ┌──────────┐  ┌──────────┐  ┌─────────┐  │
│  │ Browser  │  │ Mobile / │  │   API    │  │ GraphQL │  │
│  │ (Razor + │  │ PWA      │  │ Clients  │  │ / OData │  │
│  │ SignalR) │  │ (offline)│  │ (REST)   │  │         │  │
│  └────┬─────┘  └────┬─────┘  └────┬─────┘  └────┬────┘  │
│       │                           │                      │
├───────┴───────────────────────────┴──────────────────────┤
│                    Proxy Layer                            │
│  ┌──────────────────────────────────────────────┐        │
│  │  Apache / Nginx (Reverse Proxy, SSL, LB)     │        │
│  └──────────────────┬───────────────────────────┘        │
├─────────────────────┴────────────────────────────────────┤
│                 Application Layer                         │
│  ┌──────────────────────────────────────────────────┐    │
│  │   YuktiraERP.Web (Razor Pages, port 5001)        │    │
│  └────────────────────┬─────────────────────────────┘    │
│  ┌────────────────────┴─────────────────────────────┐    │
│  │   YuktiraERP.Api (REST /api/v1, port 5000)        │    │
│  │   ├── AuthController     ─── JWT + refresh        │    │
│  │   ├── SecurityController ─── RBAC, audit, policy  │    │
│  │   ├── WorkflowController ─── BPMN engine          │    │
│  │   ├── AIEngineController ─── Forecasting API      │    │
│  │   ├── Module Controllers ─── MM, SD, PP, QM etc.  │    │
│  │   └── Middleware: Tenant, Audit, Exception         │    │
│  └────────────────────┬─────────────────────────────┘    │
├───────────────────────┴──────────────────────────────────┤
│                   Service Layer                           │
│  ┌──────────────────────────────────────────────────┐    │
│  │  YuktiraERP.Infrastructure                        │    │
│  │  ├── AuthService       ─── JWT, lockout, MFA      │    │
│  │  ├── WorkflowService   ─── DB-backed BPMN         │    │
│  │  ├── Predictability    ─── AI + DB bridge         │    │
│  │  ├── MrpService        ─── BOM explosion          │    │
│  │  ├── AccountingService ─── GL, P&L, BS            │    │
│  │  ├── PayrollService    ─── PF/ESI/PT/TDS calc     │    │
│  │  ├── AuditService      ─── Logging + detection    │    │
│  │  ├── NotificationService ─── Email/SMS/InApp      │    │
│  │  └── DataSeeder        ─── Migration pipeline     │    │
│  └────────────────────┬─────────────────────────────┘    │
├───────────────────────┴──────────────────────────────────┤
│              Engine Layer                                 │
│  ┌──────────┐ ┌──────────┐ ┌──────────┐ ┌──────────┐    │
│  │Workflow  │ │   AI     │ │  Export  │ │  Plugin  │    │
│  │ Engine   │ │ Engine   │ │  Engine  │ │  SDK     │    │
│  └────┬─────┘ └────┬─────┘ └────┬─────┘ └────┬─────┘    │
│  ┌────┴────────────┴────────────┴────────────┴─────┐    │
│  │ Outbox → adapters · Event stream · MRP          │    │
│  │ Self-healing · Columnar cache (DuckDB/Parquet)  │    │
│  └─────────────────────────────────────────────────┘    │
├───────┴────────────┴────────────┴────────────┴───────────┤
│                   Data Layer                              │
│  ┌──────────────────────────────────────────────────┐    │
│  │  PostgreSQL 18 (~40 schemas)                      │    │
│  │  Universal journal · insert-only documents ·     │    │
│  │  outbox.messages · JSONB audit · PL/pgSQL         │    │
│  │  number ranges · partitioned MES telemetry        │    │
│  └──────────────────────────────────────────────────┘    │
└──────────────────────────────────────────────────────────┘
```

### Module Interaction Flow

```
User Action → Controller → Service → Engine (optional) → DB
                                  ↕
                         AuditMiddleware (logs everything)
                                  ↕
                         TenantMiddleware (scopes to tenant)
```

### Workflow Engine Flow

```
Definition DB (workflow_definitions + nodes + edges)
       │
       ▼
StartWorkflowAsync(workflowId, tenantId, entity, ...)
       │
       ▼
Load nodes + edges from DB → find Start node
       │
       ▼
Create WorkflowInstance (ACTIVE) → persist to DB
       │
       ▼
ProcessNodeAsync(instanceId, nodeId, data)
       │
       ├── Approval node → check approval matrix → advance
       ├── Decision node → evaluate condition → branch
       ├── Email node → send notification → advance
       ├── Task node → log action → advance
       └── End node → mark COMPLETED
       │
       ▼
WorkflowHistory recorded at each step
```

### AI Engine Pipeline

```
Controller → PredictabilityService → DB (query real sales + production data)
                                           │
                                           ▼
                                   historicalDemand (List<decimal>)
                                           │
                                           ▼
                                   AIEngine.ForecastAsync(data, periods, model)
                                           │
                               ┌───────────┼───────────────┐
                               ▼           ▼               ▼
                      Moving Avg    ExponentialSmooth   Linear Reg
                      Weighted MA   Seasonal Decomp    (R² metric)
                               │           │               │
                               └───────────┴───────────────┘
                                           ▼
                                   ForecastResult + SafetyStock calc
                                           │
                                           ▼
                                   DemandForecastDto / SafetyStockResult
```

### Plugin Hook Flow

```
API Start → PluginLoader.LoadAll()
                │
                ▼
         Scan plugins/*.dll
                │
                ▼
         Activator.CreateInstance → IYuktiraPlugin
                │
                ├── IPluginStartupHook?  → OnStartupAsync()
                ├── IPluginMenuHook?     → GetMenuItems() → sidebar merge
                ├── IPluginDocumentHook? → OnDocumentCreate() → doc events
                └── IPluginWorkflowHook? → OnWorkflowStep() → step intercept
```

---


## Monitoring & Logging

### Application Logs
- **Serilog structured logging** — console + daily rolling file (`logs/api-.log`, `logs/web-.log`, 14 retained); every HTTP request is logged with method/path/status/duration and enriched with `TenantId` and `Path` (via `UseSerilogRequestLogging` + `EnrichDiagnosticContext`). Wired in both API and Web `Program.cs`
- **Log levels**: Error, Warn, Info, Debug (configured via `MinimumLevel` in `Program.cs`; `Microsoft` source reduced to Warning)
- **Key log events**: login success/failure, workflow transitions, MRP run completion, audit flagging, plugin load errors

### Error Logs
- `ExceptionMiddleware` catches all unhandled exceptions and returns structured JSON: `{ error, message, traceId }`
- Transaction execution failures logged to `TransactionLogEntity` with `ErrorMessage` and `DurationMs`
- Workflow processing errors caught per-node; instance remains at current node for retry

### Performance Logs
- Transaction execution logs include `DurationMs` for every API-triggered transaction code
- MRP run duration tracked in-memory (future: `mrp_run_history` table)
- Export engine operations log row count + duration

### Health Checks

| Endpoint | Response | Purpose |
|----------|----------|---------|
| `GET /health` | `{ status: "Healthy", database: "Healthy", timestamp }` | Liveness + DB ping via `AddDbContextCheck` — live in both apps, anonymous |
| `GET /metrics` | Prometheus text format | Request rate/duration/counters — live via `prometheus-net` |

### Prometheus / Grafana (Live)
`/metrics` is served by `prometheus-net` (`UseHttpMetrics()` + `MapMetrics()` in the API pipeline):
- Request rate, latency, error count per endpoint (histograms + counters)
- Ready to scrape into Grafana for dashboards on traffic, error rates, and p95 latency

---

## Deployment Architecture

### Production Topology

```
                         ┌─────────────┐
                         │   Internet   │
                         └──────┬──────┘
                                │ (HTTPS :443)
                         ┌──────┴──────┐
                         │    CDN /    │
                         │  WAF (opt)  │
                         └──────┬──────┘
                                │
                         ┌──────┴──────┐
                         │   Apache    │
                         │  Reverse   │
                         │   Proxy    │
                         └──────┬──────┘
                    ┌───────────┼───────────┐
                    │           │           │
             ┌──────┴────┐ ┌───┴────┐ ┌───┴──────┐
             │  API      │ │  Web   │ │  Health   │
             │ :5000     │ │ :5001  │ │  :5000   │
             │ (scaled)  │ │(scaled)│ │  /health │
             └──────┬────┘ └────────┘ └──────────┘
                    │
             ┌──────┴──────┐
             │ PostgreSQL  │
             │ Primary +   │
             │ Read Replica│
             └─────────────┘
```

### Load Balancer (Apache example)

```apache
<Proxy balancer://api-cluster>
    BalancerMember http://api1:5000 route=api1
    BalancerMember http://api2:5000 route=api2
    ProxySet lbmethod=byrequests
</Proxy>

ProxyPass /api balancer://api-cluster/
ProxyPassReverse /api balancer://api-cluster/
```

### Multi-Tenant Routing

```
Request → TenantMiddleware
              │
              ├── X-Tenant-Id header?  → use directly
              ├── Subdomain?           → resolve from hostname
              │   (tenant1.example.com → "tenant1")
              ├── URL path prefix?     → /{tenant}/api/v1/...
              └── JWT claim?           → extract TenantId from token
                      │
                      ▼
              context.Items["TenantId"] = resolvedGuid
                      │
                      ▼
              All downstream queries scoped to tenant
```

### Database Schema Separation

The database is a single PostgreSQL 18 instance with schema-per-concern. The authoritative list comes from the EF Core `ToTable(..., schema)` configurations:

```
PostgreSQL Instance
  │
  ├── yuktira_core        → Tenants, users, system configs, document locks, status/automation/job engines
  ├── yuktira_mm          → Materials, vendors, POs, stock, movements
  ├── yuktira_sd          → Customers, sales orders, deliveries, billing
  ├── yuktira_pp          → BOMs, routings, production orders
  ├── yuktira_qm          → Inspection plans, lots, results, usage decisions
  ├── yuktira_wm          → Storage locations, bins, transfers, waves
  ├── yuktira_pm          → Equipment, maintenance plans/orders
  ├── yuktira_fi          → Chart of accounts, journal documents, AP/AR aging, assets
  ├── yuktira_hr          → Employees, leave, payroll, attendance
  ├── yuktira_crm         → Leads, opportunities, contacts, campaigns
  ├── yuktira_lims        → Samples, test results, specifications, instruments
  ├── yuktira_bi          → BI reports, dashboards, KPI snapshots
  ├── yuktira_mes         → MES (MESA-11) telemetry, confirmations, genealogy (plugin DbContext)
  ├── yuktira_workflow    → Workflow definitions, instances, history
  ├── yuktira_approval    → Approval matrices, requests, steps
  ├── yuktira_transaction → Transaction codes & permissions
  ├── yuktira_numberrange → Number range definitions
  ├── yuktira_integration → Webhooks, EDI partners, API clients, integration queue
  ├── yuktira_notification→ Notifications, delivery log
  ├── yuktira_plugin      → Plugins, settings, tenant permissions
  ├── yuktira_dashboard   → Widgets, user layouts
  ├── yuktira_customization → Column customizations, custom fields
  ├── yuktira_mrp         → MRP run history, plants, capacity levels
  ├── yuktira_audit       → Audit log
  ├── yuktira_mdg         → Master-data change requests & MDG audit
  ├── yuktira_sys         → Security import (roles, T-code assignments)
  ├── yuktira_security    → Authorization traces
  ├── identity            │
  ├── outbox              │  Platform schemas used by the modular core
  ├── audit               │  (identity, outbox, audit, common) plus the
  ├── common              │  finance/master-data family (finance, costing,
  ├── finance             │  pricing, planning, commercial, inventory,
  ├── costing             │  masterdata, people, tax, hrcrm, platform).
  ├── pricing             │
  ├── planning            │
  ├── commercial          │
  ├── inventory           │
  ├── masterdata          │
  ├── people              │
  ├── tax                 │
  ├── hrcrm               │
  └── platform            │
```

> **Note (D7):** earlier docs quoted 16 or 20 schemas; the list above is verified against the code. `yuktira_mrp` is shipped (not "planned"), CO/PS/PM/BI data live in their own or shared schemas, and `yuktira_sys`, `yuktira_mdg`, `yuktira_mes`, `yuktira_admin` and `common` are part of the picture.

### Docker Deployment

```bash
.\scripts\deploy.ps1 -Build -Run
```

Docker Compose spins up: API container, Web container, PostgreSQL. See `scripts/docker-compose.yml`.

---

