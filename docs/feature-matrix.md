# YuktiraERP Feature Matrix (`3.2.0`)

Honest comparison against SAP Business One, SAP S/4HANA Public Cloud, Oracle NetSuite, and Microsoft Dynamics 365 Business Central after completing Phases 0–9.

> Status words describe capability presence. Verification level (unit-tested vs. drill/certification) is tracked in `docs/enterprise-readiness-implementation-plan.md` §0.

| Capability | YuktiraERP `3.2.0` | SAP B1 | SAP S/4HANA Cloud | NetSuite | D365 BC | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| Multi-Tenant Isolation & Concurrency | **Implemented** | Partial | Implemented | Implemented | Implemented | EF Core global `TenantId` filters + `[ConcurrencyCheck] Version` |
| Parallel Ledgers (`0L` IFRS / `2L` GAAP / `TL` Tax) | **Implemented** | Partial | Implemented | Implemented | Partial | `LedgerGroupEntity` + `LedgerPostingEntity` + reversal-only immutability |
| OBYC / VKOA Account Determination | **Implemented** | Implemented | Implemented | Implemented | Implemented | Valuation Class × Movement Type / Tax Code matrix |
| AR Dunning (`F150`) & Batch AP / SEPA `pain.001` | **Implemented** | Implemented | Implemented | Implemented | Implemented | Dunning levels, batch AP runs, SEPA XML, Positive Pay CSV |
| Bank Statement Import (MT940, CAMT.053, CSV) | **Implemented** | Implemented | Implemented | Implemented | Implemented | Automated AR/AP reference & amount matching |
| IFRS 15 Revenue & IFRS 16 Leases | **Implemented** | Not planned | Implemented | Implemented | Partial | SSP allocation, ROU asset/liability PV & monthly schedules |
| Fixed Assets Lifecycle (Impairment/Reval/Retirement) | **Implemented** | Implemented | Implemented | Implemented | Implemented | Parallel depreciation areas + gain/loss disposal postings |
| Close Cockpit, Consolidation & Statutory Exports | **Implemented** | Partial | Implemented | Implemented | Partial | Dependency-checked close tasks, goodwill/minority/CTA, SAF-T/VAT/GST |
| Condition Pricing Simulation & Rebates | **Implemented** | Partial | Implemented | Partial | Partial | Scale discounts, freight, tax, rebate accrual; new `pricing.*` engine with stored traces (`068`) |
| ATP + Product Allocation & Sales Extras/CPQ | **Implemented** | Partial | Implemented | Implemented | Implemented | Drop-ship, 3rd-party, consignment, scheduling agreements, CPQ |
| Procurement RFx, Contracts & Supplier Portal | **Implemented** | Partial | Implemented | Implemented | Partial | Weighted bid award, evaluation/auto-block, duplicate check, `/api/v1/supplier-portal` |
| Product Costing, PLM (ECR/ECO), Kanban & TMS | **Implemented** | Partial | Implemented | Partial | Partial | Variances/WIP/settlement, variant classes, freight orders, S&OP; new `costing.*` recursive BOM rollup + activity rates (`069`) |
| Serialization, GS1 SSCC-18 & EPCIS 2.0 | **Implemented** | Partial | Implemented | Partial | Partial | Mod-10 SSCC-18 + EPCIS 2.0 JSON-LD + idempotent MES outbox |
| HR Shifts, Expenses & Country Payroll Packs | **Implemented** | Partial | Partial | Partial | Partial | `IPayrollCountryPack` + versioned `people.*` KSA rule sets (GOSI/EOSB/WPS, `070`); ZATCA Phase 1 QR + submission ledger (`073`), Phase 2 clearance pending |
| Governed Analytics, OData v4 & Forecast Backtest | **Implemented** | Partial | Implemented | Implemented | Partial | Semantic layer, `@odata.context` export, MAE/MAPE backtest registry |
| SSO (OIDC/SAML/LDAP), SCIM 2.0 & MFA Hardening | **Implemented** | Partial | Implemented | Implemented | Implemented | JIT provisioning, recovery codes, WebAuthn, normalized `identity.*` policy + single-use step-up (`071`); WebAuthn counter pending |
| GDPR Tooling (DSAR Export, Legal-Hold Erasure, RoPA) | **Implemented** | Partial | Implemented | Implemented | Implemented | Legal-hold conflict checks + anonymization |
| Low-Code Extensibility, 17-Connector Vault & EDI AS2/AS4 | **Implemented** | Partial | Implemented | Implemented | Partial | Custom fields + regex, AES-256-GCM vault, AS2 MDN, AS4 ebMS3, AsyncAPI 3.0 |
| HA Docker/Helm, PITR WAL Restore & STMS Transports | **Implemented** | Partial | Managed | Managed | Managed | `docker-compose.ha.yml`, Helm HPA/PDB, `pitr-restore.*`, signed transports; drills not yet recorded (plan §0) |
| Row-Level Security & Distributed Tracing | **Implemented (opt-in)** | Partial | Managed | Managed | Managed | `072` tenant policies, W3C `ActivitySource` + outbox spans + built-in OTLP/HTTP JSON exporter; live collector round-trip unverified |
| Field-Level Masking at Export | **Implemented** | Partial | Implemented | Partial | Partial | `IFieldPolicy` MASK/OMIT applied by `ExportService` (grid + document) with caller `Actor`; `FieldPolicyCacheService` masks on read without poisoning the canonical cache; GraphQL resolvers mask `Vendor.taxId`/`Customer.creditLimit`; log boundary still open |
| Dedicated Razor UI for Every Phase 3–8 Endpoint | **Implemented** | Implemented | Implemented | Implemented | Implemented | Unified `/Enterprise` Command Center + module `_ModuleLayout` pages |
| Live External IdP / KMS / Payment Gateway Runtime | **Partial** | Managed | Managed | Managed | Managed | Pluggable providers & schemas ready; requires live customer credentials/secrets |
