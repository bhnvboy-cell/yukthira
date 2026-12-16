# Contributing to YuktiraERP

Thank you for your interest in contributing to **YuktiraERP**! Because YuktiraERP is an enterprise ERP suite, contributions must keep the platform correct, auditable, and tenant-safe.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- **PostgreSQL 18** (required for running the full app and the live SQL migration integration test; unit tests run in-memory without PostgreSQL)
- Git

## Build & Test

```bash
git clone https://github.com/bhnvboy-cell/yukthira.git
cd yukthira/YuktiraERP

# Restore and build the full solution (core + MES plugin + tests)
dotnet restore YuktiraERP.sln
dotnet build YuktiraERP.sln -c Debug

# Run the full test suite (core + MES)
dotnet test YuktiraERP.sln -c Debug

# Optional: run the live PostgreSQL 18 migration test as well
# export YUKTIRA_MIGRATION_TEST_CONNECTION="Host=127.0.0.1;Port=5432;Database=yuktira_test;Username=postgres;Password=postgres"
# dotnet test YuktiraERP.sln -c Debug
```

Windows helper scripts: `YuktiraERP/init-db.bat`, `YuktiraERP/start.bat`, `YuktiraERP/run-api.bat`, `YuktiraERP/run-web.bat`, and `YuktiraERP/scripts/server.bat`.

## Branch & Commit Style

- **Branches:** Create feature/fix branches from `main` using descriptive names:
  - `feat/<short-topic>` (e.g., `feat/sd-rebate-settlement`)
  - `fix/<short-topic>` (e.g., `fix/billing-delivery-lookup`)
  - `docs/<short-topic>` or `chore/<short-topic>`
- **Commits:** Use [Conventional Commits](https://www.conventionalcommits.org/):
  - `feat(mm): add GS1-128 barcode parser for shop-floor kiosk`
  - `fix(fi): reject unbalanced journal entries during billing release`
  - `docs: update README quick start for Docker Compose`
  - `test(qm): add exclusive inspection lot lock conflict tests`
- Keep PRs small, focused, and reviewable.

## How to Add a Module or Plugin

### Adding a Built-In Module
1. Define domain entities and interfaces in `YuktiraERP.Core`.
2. Register the module in `ModuleCatalog` (`YuktiraERP.Infrastructure`) and implement `IYuktiraModule` (specifying dependencies for the topological DAG loader).
3. Add EF Core entity configurations in `YuktiraERP.Infrastructure/Data/Configurations/` and an idempotent SQL migration script in `YuktiraERP/database/scripts/` using the next sequential number (`105_*.sql`, etc.).
4. Expose REST endpoints under `/api/v1/<module>/...` with `[RequireAuthority("<MODULE>", "<ACTIVITY>")]` and add Razor Pages in `YuktiraERP.Web/Pages/<Module>/`.
5. Register transaction codes in `TransactionCodeService` and add unit/integration tests in `YuktiraERP.Tests`.

### Adding an External Plugin
1. Create a new class library under `YuktiraERP/src/plugins/<YourPlugin>/` referencing `YuktiraERP.PluginSdk`.
2. Implement `IYuktiraPlugin` (and `IPluginWebModule` if your plugin adds controllers, SignalR hubs, or Razor UI — see `src/plugins/YuktiraERP.Mes/` and `src/plugins/AdvancedQC/` as reference implementations).
3. Configure post-build copy to `YuktiraERP.Api`'s `plugins/` output folder so `PluginLoader` discovers it on startup.
4. Add a dedicated xUnit test project for the plugin and include it in `YuktiraERP.sln`.

## Non-Negotiable Engineering Rules

1. **Single source of truth:** Each fact is owned by one module (stock = MM/WM via `StockLedgerService`, ledger = FI, order status = SD/PP, lot = QM, partners = Master Data).
2. **No cross-module writes:** Modules communicate via public interfaces (sync checks) or domain events on the canonical transactional outbox (async effects).
3. **Immutable posted records:** Movements and journal lines post in the same transaction; corrections use reversal documents.
4. **Double entry always balances:** GL accounts come from account determination (`OBYC`/`VKOA`), never hardcoded account numbers.
5. **Tenant isolation everywhere:** `TenantId` comes from the validated JWT claim, never an untrusted request header.
6. **Server-side authorization & auditing:** Enforce RBAC, `[RequireAuthority]`, Maker-Checker, and SoD server-side.
7. Use `decimal` for money, attach UoMs to quantities, and store timestamps in UTC.
8. Make all event consumers, background jobs, and offline replays **idempotent**.
9. Mark unfinished work clearly as `STUB` in code and docs.

## Pull Request Checklist

- [ ] `dotnet build YuktiraERP.sln -c Debug` succeeds with no new warnings.
- [ ] `dotnet test YuktiraERP.sln -c Debug` passes and real test counts are reported.
- [ ] New behavior and bug fixes include unit/integration tests.
- [ ] Schema changes include a numbered idempotent script in `YuktiraERP/database/scripts/`.
- [ ] `CHANGELOG.md` and relevant `docs/` files are updated when user-facing behavior changes.

## Reporting Issues & Security

- **Bugs & feature requests:** Use the GitHub Issue templates.
- **Security vulnerabilities:** Follow [SECURITY.md](SECURITY.md) — never open a public issue.
- **Community standards:** All participants are expected to follow [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).

## License

By contributing to YuktiraERP, you agree that your contributions will be licensed under the [MIT License](LICENSE).
