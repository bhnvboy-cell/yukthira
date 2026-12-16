# YuktiraERP Architecture (`3.2.0`)

## System Overview
- **API (`YuktiraERP.Api`, port 5000)**: .NET 10 ASP.NET Core REST + HotChocolate GraphQL (`/api/graphql`) + SignalR hubs + OpenAPI/Swagger + AsyncAPI 3.0.
- **Web UI (`YuktiraERP.Web`, port 5001)**: Razor Pages (`_ModuleLayout`), installable PWA (`manifest.json` + `sw.js`), reverse proxy to API.
- **Infrastructure (`YuktiraERP.Infrastructure`)**: EF Core + PostgreSQL 18 (schema-per-module, `001–073` SQL migrations), global `TenantId` query filters, `[ConcurrencyCheck] Version`, `AuditInterceptor`, transactional outbox, AES-256-GCM column encryption (`IKeyProvider`), hybrid Memory/Redis caching (`IMasterDataCacheService`), opt-in tenant row-level security (`072`), and W3C `ActivitySource` tracing with redaction plus a package-free OTLP/HTTP JSON exporter (`Telemetry:Otlp:Endpoint`).
- **Plugins & Engines**: `YuktiraERP.PluginSdk`, `WorkflowEngine`, `AIEngine`, `ExportEngine`, `YuktiraERP.Mes.*`, `DairyExtension`, `AdvancedQC`, `ExtraReports`.
