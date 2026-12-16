# YuktiraERP — Security, Setup, Configuration, Testing & Operations

> Moved from the root README. See also [security.md](security.md), [performance.md](performance.md), and [ha-dr.md](ha-dr.md).

## Security

### RBAC
Five built-in roles enforced at the authorization policy level:

| Role | Code | Policy | Access |
|------|------|--------|--------|
| Super User | `SUPER_USER` | `SuperUser` | Global admin — impersonate, unlock, manage tenants, override approvals |
| Admin | `ADMIN` | `AdminOrAbove` | Tenant admin — user management, config, dashboard customization |
| Power User | `POWER_USER` | `PowerUserOrAbove` | Operational with configuration rights — approval matrices, number ranges |
| Normal User | `NORMAL_USER` | — | Standard transaction execution, document creation |
| Read-Only | `READ_ONLY` | — | View dashboards, run reports, no mutations |

- Claims-based `[Authorize(Policy = "...")]` on all controllers
- Transaction-level permissions via `TransactionPermissionEntity` (role/user granular)
- Super user powers defined in `super_user_permissions` table (can override approvals, unlock docs, reset passwords, impersonate, etc.)

### Password Policy
- Configurable minimum length (default 8) via `auth.password_min_length` system config
- Configurable max failed attempts (default 5) via `auth.max_login_attempts` system config
- Account lockout after exceeding failed attempts (`locked_until` field on user)
- Password change tracking (`password_changed_at`)
- MFA support via `mfa_enabled` / `mfa_secret` columns (TOTP-ready)

### Suspicious Activity Detection
- `AuditMiddleware` logs every API call with `ActionType.API_CALL`
- `is_suspicious` flag on `audit_log` — triggered by:
  - Login from new IP/device (via `LOGIN_ALERT` notification)
  - Failed login spikes (5+ from same IP in 24h)
  - DELETE actions between midnight and 5am
  - Login IP vs device mismatch
- `AuditService.DetectAndFlagSuspiciousAsync()` for bulk detection
- `GET /api/v1/security/suspicious-activity` — paginated flagged entries
- `POST /api/v1/security/suspicious-activity/detect` — run detection engine

### Compliance
- **Full audit trail** — every CREATE, UPDATE, DELETE, LOGIN, APPROVAL, EXPORT, API_CALL is logged with old/new value snapshots (JSONB), IP, device, user agent, session ID
- **Immutable audit log** — append-only; no DELETE/UPDATE exposed (soft-flagged only)
- **Data isolation** — multi-tenant with TenantMiddleware enforcing tenant context per request; all entities scoped to `tenant_id`
- **GDPR-ready** — user data includes `phone`, `email` with soft-delete; audit stores minimal PII; retention configurable
- **GMP-ready** — inspection lot traceability (source document, batch/serial), usage decisions, material master change history via audit
- **ISO 27001 alignment** — access control (RBAC), password policy, audit logging, incident detection (suspicious flagging), session management (JWT expiry + refresh rotation)

---

## Installation & Setup

### Option 1: Quick Start (PostgreSQL)

```batch
git clone https://github.com/bhnvboy-cell/yukthira.git
cd yukthira
cd YuktiraERP
init-db.bat    (first run only — creates the yuktira_erp database and loads sample data)
start.bat
```

Opens at **http://localhost:5001** — login with `superadmin` / `yuktira123`, client `1000`.

### Option 2: Manual (API + Web separately)

```bash
# Build
dotnet restore YuktiraERP.sln
dotnet build YuktiraERP.sln -c Debug

# Terminal 1 — API (port 5000)
cd src/YuktiraERP.Api
dotnet run
# Swagger: http://localhost:5000/swagger
# All REST endpoints are versioned under /api/v1/

# Terminal 2 — Web UI (port 5001)
cd src/YuktiraERP.Web
dotnet run
# Browser: http://localhost:5001
```

### Option 3: Initialize the Database

```batch
# 1. Run the DB bootstrap script (creates yuktira_erp, applies pending migrations 001–104, seeds sample data)
init-db.bat

# 2. Connection string (both API and Web use the same key)
#    src/YuktiraERP.Api/appsettings.Development.json
#    src/YuktiraERP.Web/appsettings.Development.json
#    "YuktiraDb": "Host=127.0.0.1;Port=5432;Database=yuktira_erp;Username=postgres;Maximum Pool Size=200;Timeout=15"

# 3. Run each app (or just use start.bat)
run-api.bat
run-web.bat
```

### Option 4: Docker

```bash
cd scripts
.\deploy.ps1 -Build -Run
# OR
docker-compose -f scripts\docker-compose.yml up -d
```

### Option 5: Server Mode (Network Access)

```batch
run-api.bat    (terminal 1 — API on 0.0.0.0:5000)
run-web.bat    (terminal 2 — Web UI on 0.0.0.0:5001)
```
Other computers can connect via `http://<server-ip>:5001`.

### Default Login

| User | Role | Password | Client |
|------|------|----------|--------|
| superadmin | Super User | yuktira123 | 1000 |
| admin | Admin | yuktira123 | 1000 |
| manager | Power User | yuktira123 | 1000 |
| user | Normal User | yuktira123 | 1000 |
| readonly | Read-Only | yuktira123 | 1000 |

### Debugging

- **API logs**: stdout with structured logging via `Console`
- **Audit logs**: query `GET /api/v1/security/compliance/audit-log` with optional filters (module, date range)
- **Error logs**: all unhandled exceptions are logged via `ExceptionMiddleware`
- **SQL logging**: enable `Debug` log level in `appsettings.Development.json` to see EF Core queries

### 8. Configure Tenants

Tenants are seeded via SQL in `001_core_schema.sql`. Each tenant has a `code` (e.g. `DEMO`) and `name`. The login form's `ClientNumber` field maps to `Tenant.Code`.

To add a tenant:
```sql
INSERT INTO yuktira_core.tenants (name, code, status, max_users)
VALUES ('New Corp', 'NEWCO', 'ACTIVE', 50);
```

### 9. Add a New Module

1. Define entities in `AllEntities.cs`
2. Add `DbSet<T>` in `YuktiraDbContext`
3. Create a controller in `Controllers/Modules/` with `IRepository<T, Guid>` + `ITenantContext`
4. Add configuration class in `Data/Configurations/` for schema mapping
5. Build → module available at `api/v1/xx/[controller]`

### 10. Build a Plugin

See `docs/plugin-development.md` for full SDK reference, hook examples, and deploy steps.

---

## Performance Benchmarks

*Historical benchmarks — measured on dev hardware (i7-12700H, 16GB RAM, SSD, PostgreSQL 16 local); not yet re-run on PostgreSQL 18.*

| Operation | Avg Time | P99 Time | Notes |
|-----------|----------|----------|-------|
| API request (no DB) | <5ms | 15ms | JWT validation + middleware |
| API request (simple query) | 15–30ms | 80ms | Single entity fetch via IRepository |
| Login + JWT generation | 25ms | 60ms | Password hash verify + token create |
| Refresh token rotation | 20ms | 50ms | Revoke old + insert new |
| Workflow: start instance | 30ms | 90ms | Load nodes, create instance, persist |
| Workflow: process node | 15ms | 45ms | Load edges, update instance, save history |
| AI: Moving Average (12pts) | 1ms | 2ms | Pure in-memory math |
| AI: Linear Regression (12pts) | 2ms | 5ms | O(n) slope/intercept calc |
| AI: Seasonal Decomposition (24pts) | 5ms | 12ms | Deseasonalize + trend + reseasonalize |
| AI: Holt-Winters (12pts, season=4) | 3ms | 8ms | Triple exponential smoothing |
| AI: ARIMA (12pts, p=1,d=1,q=1) | 4ms | 10ms | Differencing + AR + MA |
| AI: Anomaly detection (12pts, ZScore) | 1ms | 3ms | Z-score calculation + threshold |
| AI: Forecast dashboard (1 material) | 80ms | 200ms | DB query + 3 model forecasts + anomaly scan |
| MRP run (100 materials) | 350ms | 900ms | BOM explosion + shortage check + orders |
| MRP multi-plant (100 materials, 3 plants) | 600ms | 1.5s | Cross-plant planning + vendor LT |
| MRP capacity leveling (14 days) | 150ms | 400ms | Work center load calc + suggestions |
| Demand prediction (PredictabilityService) | 60ms | 150ms | DB query + AI ForecastAsync |
| Safety stock calc (single material) | 25ms | 60ms | DB demand query + formula |
| Export: 1000 rows to XLSX | 120ms | 250ms | ClosedXML workbook creation |
| Export: 1000 rows to PDF | 400ms | 1.2s | DinkToPdf HTML→PDF conversion |
| Export: 1000 rows to CSV | 10ms | 30ms | StreamWriter + string concat |
| Audit log query (100 entries) | 40ms | 120ms | OrderBy Desc + Skip/Take |
| Suspicious detection (24h scan) | 200ms | 500ms | Scans up to 50k entries per tenant |

---


## Configuration

### appsettings.json Structure
| Section | Key | Description | Default |
|---------|-----|-------------|---------|
| `ConnectionStrings` | `YuktiraDb` | PostgreSQL connection string | — |
| `Jwt` | `Secret` | JWT signing key (min 32 chars) | — |
| `Jwt` | `AccessTokenExpirationHours` | Token lifetime | 8 |
| `Jwt` | `RefreshTokenExpirationDays` | Refresh token lifetime | 7 |
| `MultiTenant` | `Mode` | Tenant resolution: Subdomain / Header / Path | Subdomain |
| `MultiTenant` | `DefaultTenant` | Fallback tenant code | demo |
| `Features` | `EnableMFA` | Multi-factor authentication | false |
| `Features` | `EnableAudit` | Audit logging | true |
| `Features` | `EnableWorkflow` | Workflow engine | true |
| `Features` | `EnablePlugins` | Plugin system | true |
| `Features` | `EnableMrp` | MRP engine | true |
| `Features` | `EnableAI` | AI forecasting | true |
| `Email` | `SmtpHost` | SMTP server | smtp.yuktira.com |
| `Email` | `SmtpPort` | SMTP port | 587 |
| `SMS` | `Provider` | SMS provider (Twilio) | Twilio |

### Environment-Specific Overrides
Override settings per environment using `appsettings.{Environment}.json`:
```json
// appsettings.Development.json
{
  "ConnectionStrings": {
    "YuktiraDb": "Host=localhost;Port=5432;Database=yuktira_erp_dev;..."
  }
}
```

### System Configuration (Database)
Settings stored in `yuktira_admin.system_config` table override `appsettings.json` at runtime:

```sql
SELECT * FROM yuktira_admin.system_config WHERE tenant_id = '<tenant-id>';
```

| Category | Key | Description |
|----------|-----|-------------|
| Auth | password.min_length | Minimum password length (default: 8) |
| Auth | login.max_attempts | Max failed login attempts before lockout (default: 5) |
| Auth | login.lockout_minutes | Lockout duration in minutes (default: 30) |
| Audit | audit.retention_days | Days to retain audit logs (default: 365) |
| Notifications | email.enabled | Enable email notifications |
| Backup | backup.schedule_cron | Cron expression for automated backup |

### Number Range Configuration
Document numbering is configured in `yuktira_admin.number_range_definition`:

| Module | Code | Prefix | Example |
|--------|------|--------|---------|
| MM | MAT | MAT- | MAT-1001 |
| SD | CUST | CUST- | CUST-1001 |
| SD | SO | SO- | SO-50001 |
| FI | VOUCHER | V- | V-10001 |
| PO | PO | PO- | PO-10001 |
| HR | EMP | EMP- | EMP-1001 |

---


## Testing Guide

### Test Project Structure
```
src/YuktiraERP.Tests/
├── AuthServiceTests.cs            # Login validation, password policy, lockout
├── WorkflowServiceTests.cs        # Start workflow, inactive guard
├── IntegrationHubTests.cs         # Webhook CRUD, API client validation, IP whitelist
├── TaxServiceTests.cs             # Tax calc, posting, duplicate codes
├── EdiServiceTests.cs             # EDIFACT/X12 convert + parse round-trips
├── CostAllocationServiceTests.cs  # Proportional split, guards, utilization
├── LocalizationServiceTests.cs    # Languages, translations, tenant scoping
├── CurrencyServiceTests.cs        # Rates, conversion, inverse
├── EntityBehaviorTests.cs         # Domain rules on SalesOrderLine/AR/PO/asset
└── WebhookServiceTests.cs         # Retry scope, supported events, inactive guard
```

### Running Tests
```bash
cd src/YuktiraERP.Tests
dotnet test                          # Run all tests
dotnet test --filter "Category=Unit" # Filter by trait
dotnet test -v n                     # Verbose output with test names
```

### Writing Tests
```csharp
// Arrange — set up in-memory DB
var options = new DbContextOptionsBuilder<YuktiraDbContext>()
    .UseInMemoryDatabase(Guid.NewGuid().ToString())
    .Options;
var db = new YuktiraDbContext(options);

// Act — call the service
var result = await service.LoginAsync(request, ip, device);

// Assert
Assert.NotNull(result);
Assert.Equal("admin", result.UserProfile.Username);
```

### Test Categories
| Category | What It Covers | Examples |
|----------|---------------|----------|
| Unit | Individual service methods in isolation | Auth login validation, webhook registration |
| Integration | Service + DB combined (in-memory) | Full login flow, workflow start |
| Security | Auth bypass, password policy, IP restrictions | Locked user rejection, IP whitelist check |

### Best Practices
- Use `UseInMemoryDatabase` with unique DB names per test (use `Guid.NewGuid().ToString()`)
- Mock external HTTP calls (webhook dispatch), not the DB
- Test both happy path and failure cases (wrong password, locked user, inactive workflow)
- Keep tests independent — each test creates its own DB context
- Aim for >70% code coverage on service layer

---

## Backup & Disaster Recovery

### Scripts
| Script | Purpose |
|--------|---------|
| `scripts/backup.ps1` | Full DB backup (custom format via pg_dump), auto-rotate last 30. Auto-detects PostgreSQL bin (PATH or `C:\Program Files\PostgreSQL\13-18\bin`); defaults to user `postgres` at `127.0.0.1:5432` matching the app; pass `-Password` if required |
| `scripts/restore.ps1` | Restore from backup file (prompts confirmation, uses latest if no arg); same auto-detection and defaults as backup |
| `database/backup/disaster_recovery.md` | Full DR plan with RPO/RTO targets |

### Quick Commands
```powershell
# Backup
.\scripts\backup.ps1

# Restore (prompts for confirmation)
.\scripts\restore.ps1 -BackupFile ".\database\backup\yuktira_erp_20240101_020000.sql"
```

### Scheduler Setup (Windows Task Scheduler)
```powershell
$action = New-ScheduledTaskAction -Execute "PowerShell.exe" -Argument "-File `"$PWD\scripts\backup.ps1`""
$trigger = New-ScheduledTaskTrigger -Daily -At 2AM
Register-ScheduledTask -TaskName "YuktiraERP Backup" -Action $action -Trigger $trigger -RunLevel Highest
```

### Recovery Strategy
| Scenario | Action | Estimated RTO |
|----------|--------|---------------|
| Database corruption | Restore latest backup | < 2 hours |
| Server failure | Deploy new server, restore latest backup | < 4 hours |
| Accidental data loss | Point-in-time recovery from WAL (if configured) | < 1 hour |
| Full region outage | Promote DR replica in secondary region | < 15 minutes |

See `database/backup/disaster_recovery.md` for detailed runbook.

---


## Known Limitations

- **Database-dependent tests skip without PostgreSQL**: the SQL migration test runs only when `YUKTIRA_MIGRATION_TEST_CONNECTION` is set; run the suite against a database copy before production.
- **Stock ledger projection**: All stock mutations now route through the canonical append-only `StockLedgerService` (`v_stock_on_hand` view); `yuktira_mm.stock_balances` remains as a reconcilable stored projection for read compatibility.
- **MES edge telemetry** stays in the MES partitions (`yuktira_mes`); confirmation, consumption, and scrap postings bridge to ERP via `MesErpPostingBridge` and `MesErpOutboxAdapter` (movements 101/261/551).
- **Benchmarks** in the Performance section are historical dev-hardware numbers; they have not yet been re-run on PostgreSQL 18.
- **The full changelog** lives in [`CHANGELOG.md`](CHANGELOG.md); README release notes are a summary.

## Troubleshooting

| Symptom | Cause | Fix |
|---------|-------|-----|
| Login page loops back | Expired session or cookie rejected | Clear the `.AspNetCore.Cookies` cookie, log in again |
| `Jwt:Secret is not configured` at startup | Missing configuration | Set `Jwt__Secret` env var or `Jwt:Secret` in `appsettings.Development.json` |
| API returns 401 with a token | Token expired (default 8h) | Log in again / refresh token |
| Migration script fails during seed | Pending SQL references a schema missing from the DB copy | Restore the DB copy, apply scripts in order, check the DataSeeder warning log |
| Print opens the browser dialog instead of a PDF | Server PDF needs the native `wkhtmltox` library | Use Save-as-PDF in the dialog, or install `wkhtmltox` |

## Documentation

- `docs/user-guide.md` — comprehensive end-user guide: getting started, 36 modules, 172 T-codes, workflows, troubleshooting
- `docs/feature-matrix.md` — enterprise feature coverage matrix
- `docs/architecture.md` — tech stack, patterns, scalability
- `docs/api-reference.md` — all REST API endpoints
- `docs/security.md` & `docs/threat-model.md` — security controls, RBAC/SoD, encryption, threat model
- `docs/ha-dr.md` & `database/backup/disaster_recovery.md` — HA/DR architecture, PITR, backup scripts, RPO/RTO targets
- `docs/finance-depth.md`, `docs/sales-procurement.md`, `docs/manufacturing-logistics.md`, `docs/hr-crm-analytics.md`, `docs/platform-extensibility.md` — domain deep dives
- `docs/migration-from-sap.md` & `docs/performance.md` — SAP migration guide and load-testing guide
- `CHANGELOG.md` — full release history

## Deployment Options

| Method | Command | Access |
|--------|---------|--------|
| Quick start (PostgreSQL) | `init-db.bat` then `start.bat` | http://localhost:5001 |
| Run API only | `run-api.bat` | http://localhost:5000 (Swagger: `/swagger`) |
| Run Web only | `run-web.bat` | http://localhost:5001 |
| Docker | `.\scripts\deploy.ps1 -Build -Run` | http://localhost:5001 |
| Production (PostgreSQL) | `init-db.bat` then `run-api.bat` + `run-web.bat` | Configured URL |
| Apache proxy | See `apache-config/yuktira-erp.conf` | https://erp.yourdomain.com |
| Database install | `init-db.bat` | Creates DB, applies 001–104, seeds sample data |
| Stop all | `kill.bat` | Stops running YuktiraERP dotnet processes |
| Backup | `.\scripts\backup.ps1` | Daily pg_dump |
| Restore | `.\scripts\restore.ps1 -BackupFile <file>` | Point-in-time recovery |

