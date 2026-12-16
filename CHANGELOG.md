# Changelog

All notable changes to **YuktiraERP** are documented in this file.

## [Unreleased]
### Added
- **Multi-Portal Suite (`erp.*`, `talent.*`, `access.*`):** Cross-subdomain Cookie SSO (`.YuktiraERP.SSO` + shared DataProtection key ring), `PortalHostMiddleware` with host-level T-code fencing (`403` + target portal link), 9-dot App Switcher, YARP (`appsettings.ReverseProxy.json`), and Nginx (`nginx/yuktira-portals.conf`).
- **Event-Driven Identity Provisioning (IPS):** `IdentityProvisioningService` + `HrLifecycleOutboxAdapter` automating Joiner (birthright roles + SCIM 2.0), Mover (grace-period revocation + automated ARQ + default CDP), and Leaver (immediate account lock, session/EAM revocation, ARQ cancellation, SCIM deactivation).
- **Access Governance (`iam_grc` schema — `GRC_ARQ`, `GRC_TRK`, `GRC_INB`, `GRC_SOD`, `GRC_EAM`, `GRC_UAR`, `GRC_BRM`):** MSMP workflow router (Paths A/B/C), SoD simulation + Mitigating Control validation, Maker-Checker, delegation/detour, SLA escalation, UAR auto-revocation, and EAM controller log reviews (`/api/grc/*` + `/Access/*` Razor UI).
- **SuccessFactors Talent Suite (`hcm_sf` schema — `SF_EC`, `SF_RBP`, `SF_GM`, `SF_PM`, `SF_CDP`, `SF_LMS`, `SF_SCM`):** Employee Central, RBP target populations, Objectives & KPIs (100% weightage & ≥3-goal rule), 360° Performance Reviews with Rating Matrix (`Outstanding`, `Excellent`, `Strong`, `Meets Expectations`, `Needs Improvement`), Calibration Levels, 3×3 9-Box Matrix, Career Development Plans, LMS mandatory qualification gate on `GRC_ARQ`, and declarative `SfBusinessRuleEngine` (`/api/talent/*` + `/Talent/*` Razor UI).
- **PostgreSQL 18.4 DDL & Tests:** Migration `105_iam_grc_and_hcm_sf.sql` with strict `ENABLE` + `FORCE ROW LEVEL SECURITY` (`app.tenant_id`), **194** registered T-codes, and `MultiPortalSuiteTests` (**913 passing tests**: 903 core + 10 MES).

## [3.2.3] — 2026-12-16

### Added
- **Live Sales-Order Pricing & Tax Separation:** `SOController.Create` drives each line through `IConditionPricingService`; output-tax conditions (`AccountKey=MWS`, `MWST`, `TAX`) are reported separately from net and persisted on `SalesOrderEntity`/`SalesOrderLineEntity` (migration `077`).
- **Audit-Log Field Policy Boundary:** `AuditService` applies tenant-wide `IFieldPolicy` (`MASK`/`OMIT`) to structured `OldValue`/`NewValue` audit payloads before persistence.
- **Number Ranges, Locking, Stock Ledger & Business Partners:** Parallel-safe PostgreSQL advisory-lock number ranges (`082`), pessimistic per-document locking with timeout/override (`083`), canonical append-only `StockLedgerService` (`084`/`101`, with all legacy direct stock mutations eliminated), Business Partner roles (`085`), and GDPR partner erasure.
- **Automation Core & Outbox Adapters:** Insert-only status log (`086`), exception worklist (`087`), auto-action rules (`088`), canonical outbox adapters (`089` — `FinancialEventOutboxAdapter`, `MesErpOutboxAdapter` bridging MES 101/261/551 movements via `MesErpPostingBridge.DispatchPendingToOutboxAsync`), and job scheduler (`090`).
- **Position-Based Authority, SoD, Validity & Access Reviews:** 22 standard job positions across 12 modules (`PositionAuthorityCatalog`), runtime `[RequireAuthority]` enforcement across MM/FI/SD/PP/QM/PM/WM/HR/CO/CRM/MD, SoD checks, time-limited validity windows + periodic recertification (`103`), self-service position access requests, and org-level scoping (Plant, Company Code, Max Amount).
- **Approvals, Delegations & QM Locking:** Server-side maker-checker enforcement in `ApprovalService`, next-approver assignment on `/Approval/Pending`, SAP-style out-of-office approval delegations (`/Approval/Delegations`, `102`), and exclusive locking on QM Inspection Lots (`/QM/InspectionLot/Edit`).
- **Emergency Firefighter Access (EAM):** 1–8h time-boxed elevated sessions with mandatory ticket reference, maker-checker grant rule, and automatic action audit logging (`/Admin/Firefighter`, `104`).
- **Enterprise Workbenches & RTL Support:** `/MM/P2PSlice` (end-to-end PR → PO → GR → QM Lot → 21 CFR Part 11 E-Sign UD → Stock → Journal → AP workbench), `/MM/Kiosk` (GS1-128 barcode scanner), `/Admin/SetupWizard`, `/Admin/MigrationCockpit`, `/BI/JournalAnalytics`, `/Admin/CustomFields`, `/Admin/TransportWorkbench`, Change History on `/Transactions/DocumentFlow`, and Arabic (`ar`) RTL CSS (`wwwroot/css/rtl.css`).
- **First-Run Credential Hardening:** Seeded accounts enforce `MustChangePassword` on first login; non-Development deployments generate a one-time cryptographically random initial password printed once to stdout.
- **Public Release Packaging & Governance:** GitHub Actions CI (`.NET 10` + PostgreSQL 18 + live migration test) and automated `v*` release workflow (`win-x64` / `linux-x64` zips, `SHA256SUMS.txt`, GHCR Docker images), single-command `docker compose up`, `SECURITY.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, Issue/PR templates, and Dependabot.

### Changed
- **Tenant Isolation:** `TenantMiddleware` runs after authentication in both API and Web so `TenantId` always comes from the validated JWT claim, failing closed in production contexts.
- **Account Determination & Billing:** `SalesBillingService` resolves AR/revenue/freight/tax accounts via `IAccountDeterminationService` (OBYC/VKOA), rejects unbalanced journals, and matches deliveries by `SoNumber` with fallback to `DeliveryNumber`.

### Tests
- **902 passing** (892 core + 10 MES), 0 failed, 1 skipped without live PostgreSQL 18 (`YUKTIRA_MIGRATION_TEST_CONNECTION`).

### Upgrade Notes (`3.1.x` → `3.2.3`)
1. Back up your PostgreSQL 18 database before upgrading.
2. Apply idempotent SQL migrations through `104_firefighter_and_org_scope.sql` (applied automatically on startup or via `init-db.bat`).
3. Set `Jwt__Secret` (minimum 32 characters), `Encryption__Key`, and `ConnectionStrings__YuktiraDb` via environment variables or a secret manager before starting in non-Development mode.
4. On fresh Production installs, capture the one-time generated initial password printed to stdout and change it on first login.

## [3.2.2] — 2026-12-10
### Added
- **SCIM 2.0 idempotency + deactivation revocation:** new `IScimProvisioner`/`ScimProvisioner` and `identity.scim_resources` ledger (migration `076`) keyed by `(tenant, resourceType, externalId)`. Replayed `/scim/v2/Users` creates reuse or reactivate the linked local user instead of duplicating it; `DELETE /scim/v2/Users/{id}` revokes refresh tokens and durably marks the mapping deleted. `ScimProvisionerTests` (7).

## [3.2.1] — 2026-12-10
### Added
- **ZATCA Phase 2 e-invoice envelope:** `EInvoiceSubmissionService` builds and persists UBL 2.1 (`UblXml`/`UblHash`), applies `IZatcaCryptoStamp`, and delegates clearance to `IZatcaClearanceClient` (migration `075`; `EInvoiceSubmissionTests` expanded to 11).
- **WebAuthn hardening:** signature-counter monotonicity, credential revocation, idempotent re-registration, and `assert`/`revoke` endpoints (`WebAuthnHardeningTests`, 6).

## [3.2.0] — 2026-12-09
### Added (Phases 0–9 Enterprise Upgrade)
- **Phase 0**: HMAC-SHA256 webhook signatures (`X-Yuktira-Signature` + 300s replay window), forced password change on first login (`MustChangePassword`), and `docs/feature-matrix.md`.
- **Phase 1**: k6 load suite (`tests/load/`), PG 18 `COPY` large-dataset seeder, `055` partitioning/indexes/materialized view, `IMasterDataCacheService`, and `docs/performance.md`.
- **Phase 2**: HA Docker Compose (`docker-compose.ha.yml`), Helm chart (`deploy/helm/yuktira`), WAL PITR scripts (`pitr-restore.*`, `verify-backup.ps1`), STMS signed transport packages, tenant lifecycle, and `docs/ha-dr.md`.
- **Phase 3**: AES-256-GCM with versioned `IKeyProvider`, OIDC/SAML/LDAP SSO + SCIM 2.0, MFA recovery codes + WebAuthn + step-up auth, SAP-style org authorization & field masking, scoped OAuth2, GDPR tooling, security CI scans, `SECURITY.md`, `docs/threat-model.md`, and `docs/security.md`.
- **Phase 4**: Parallel ledgers (`0L`/`2L`/`TL`), MT940/CAMT.053/CSV bank import & auto-match, IFRS 15, IFRS 16, fixed-asset lifecycle events, SEPA `pain.001`, Positive Pay, dependency-checked Close Cockpit, and `docs/finance-depth.md`.
- **Phase 5**: Condition-trace pricing simulation & rebates, ATP + product allocation, sales extras/CPQ, RFx scoring/award, supplier portal API, vendor evaluation/blocking, duplicate detection, and `docs/sales-procurement.md`.
- **Phase 6**: Product costing roll-up/variances/settlement, variant config, ECR/ECO PLM, Kanban, GS1 SSCC-18 & EPCIS 2.0, TMS freight orders, S&OP demand plans, MES outbox idempotency, and `docs/manufacturing-logistics.md`.
- **Phase 7**: Shift/overtime eval, pluggable `IPayrollCountryPack` (`IN` PF/ESI/PT/TDS, `SA` GOSI/WPS, `GENERIC`), CRM journeys, semantic layer + OData v4 export, forecast backtesting, and `docs/hr-crm-analytics.md`.
- **Phase 8**: Custom entity fields, 17-connector catalog + encrypted vault, AS2 MDN / AS4 ebMS3, AsyncAPI 3.0, API versioning/deprecation headers, 6-language + Hijri i18n + country COA templates, PWA (`manifest.json`/`sw.js`), `axe-core` CI, and `docs/platform-extensibility.md`.
- **Phase 9**: PG 18 CI, CycloneDX SBOM, Stryker mutation gate, Playwright E2E, contract tests, 4 industry demo datasets (`data/demo/`), and full documentation suite (`architecture.md`, `api-reference.md`, `user-guide.md`, `migration-from-sap.md`).

## [3.1.0] — 2026-12
### Added
- Multi-tenant EF Core global query filters, authenticated/paged GraphQL, optimistic concurrency (`Version`).
- OBYC/VKOA account determination, org structure (OX02) and intercompany clearing (OBYA), F150 dunning, F110 payment run, landed cost, OVA8 credit-hold gate, regional e-invoicing (GST IRN / ZATCA / PEPPOL).
- Unified `FI`/`QM` module layout, streaming reverse proxy, GHCR CI/CD workflows.

## [3.0.0] — 2026-11
### Added
- Modular monolith foundation: `IYuktiraModule` contract with topological DAG loader, `IYuktiraPlugin` extension contract and hooks.
- Auditing interceptor with field-level diffs and redaction; multi-hop UOM conversion; document flow graph (`common.document_references`); recursive MRP.
