# YuktiraERP

**Enterprise ERP Platform — Intelligence Driven (NR LABS)**
*Motto: "Nothing happens without planning."*

[![CI](https://github.com/bhnvboy-cell/yukthira/actions/workflows/ci.yml/badge.svg)](https://github.com/bhnvboy-cell/yukthira/actions/workflows/ci.yml)
[![Build](https://img.shields.io/badge/.NET-10.0-512BD4)](#supported-versions)
[![Database](https://img.shields.io/badge/PostgreSQL-18-336791)](#supported-versions)
[![Tests](https://img.shields.io/badge/tests-913%20passing-brightgreen)](docs/configuration-and-operations.md#testing-guide)
[![Modules](https://img.shields.io/badge/modules-36-blue)](docs/modules-and-screenshots.md#module-overview)
[![T-Codes](https://img.shields.io/badge/T--codes-194-blue)](docs/modules-and-screenshots.md#transaction-code-sidebar)
[![License](https://img.shields.io/badge/license-MIT-lightgrey)](LICENSE)

**Version 3.2.3** | **December 2026**

> **Naming Note:** **YuktiraERP** (Sanskrit: *Yukti* — logic, strategy) is the canonical product and codebase name. The legacy GitHub repository slug `yukthira` is retained for backwards compatibility.

**YuktiraERP** is an open-source, self-hosted alternative for enterprise ERP suites such as SAP Business One and S/4HANA Cloud Public Edition. Built on **.NET 10** and **PostgreSQL 18** with schema-per-module isolation, it delivers end-to-end Finance, Supply Chain, Manufacturing, Quality, HR, CRM, BI, and built-in MESA-11 Shop-Floor Execution (MES) in a single deployable platform with fast setup, low total cost of ownership, and full operational independence. See [docs/feature-matrix.md](docs/feature-matrix.md) for the detailed capability comparison.

![YuktiraERP Dashboard](docs/screenshots/dashboard.png)

---

## Features at a Glance

- **36 Integrated Modules, 194 Transaction Codes & Multi-Portal Suite:** Full coverage across ERP (`erp.*`), **Yuktira Talent — SuccessFactors** (`talent.*`: Employee Central, Objectives & KPIs, 360° Performance & 9-Box Calibration Matrix, Career Development, LMS), and **Yuktira Access — GRC/IAG** (`access.*`: Access Request MSMP Workflow, SoD Simulation, Firefighter EAM, UAR Recertification) with cross-subdomain SSO and 9-dot App Switcher.
- **Built-in MESA-11 MES (`Yuktira MES`):** First-class shop-floor execution plugin with OEE, SPC control charts (`Cp`/`Cpk`), edge telemetry ingestion, and outbox-bridged ERP inventory/costing postings.
- **Double-Entry Finance & Parallel Ledgers:** Enforced balanced Universal Journal (`0L`/`2L`/`TL`), OBYC/VKOA account determination, fiscal period locking, IFRS 15/16, bank reconciliation, FX revaluation, dunning (`F150`), payment runs (`F110`), and regional e-invoicing (ZATCA Phase 2 / GST / PEPPOL).
- **Canonical Append-Only Stock Ledger & Recursive MRP:** FEFO/FIFO batch depletion, moving-average valuation, multi-hop UOM conversion, multi-level BOM explosion, and event-driven MRP proposals.
- **End-to-End O2C & P2P Traceability:** Immutable document flow graph with 3-way match, condition pricing with tax separation, and an end-to-end P2P vertical slice workbench (`PR → PO → GR → QM Lot → 21 CFR Part 11 E-Sign UD → Stock → Journal → AP`).
- **Enterprise Security & Governance:** Multi-tenant isolation, 22 position-based authority templates across 12 modules (`[RequireAuthority]`), SoD conflict detection, Maker-Checker approvals with out-of-office delegations, time-boxed Firefighter Access (EAM), OIDC/SAML/LDAP SSO, SCIM 2.0, TOTP/WebAuthn MFA, and AES-256-GCM encryption.
- **AI, Analytics & Process Industry Engine:** NL2SQL querying, 9 ML forecasting models, AI Vision Quality Gate, DuckDB/Parquet columnar journal analytics, and ESG emissions ledger.
- **Extensibility & Low-Code:** Topological DAG module loader, Plugin SDK (`IPluginWebModule`), tenant custom fields, BPMN workflow designer, HMAC-signed DEV → QA → PROD configuration transport, and EDI (EDIFACT/X12/AS2/AS4).
- **Global & Shop-Floor Ready:** 7+ languages including Arabic (`ar`) with automatic RTL layout, PWA offline sync, responsive mobile/tablet UI, and GS1-128 barcode kiosk.
- **Verified Quality:** **913 automated tests passing** (903 core + 10 MES; 1 live-PG18 migration test skipped when `YUKTIRA_MIGRATION_TEST_CONNECTION` is unset) and **001–105** idempotent SQL migrations with PostgreSQL 18 Row-Level Security (`app.tenant_id`).

---

## Supported Versions

| Component | Requirement |
|---|---|
| **.NET SDK** | [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) |
| **Database** | PostgreSQL 18 (required — migrations `001–104` and seeding run automatically on startup) |
| **Container Runtime** | Docker Engine + Docker Compose v2 (for container deployment) |

---

## Quick Start

### Option 1: Docker (Single Command — Recommended)

```bash
git clone https://github.com/bhnvboy-cell/yukthira.git
cd yukthira/YuktiraERP/scripts
docker compose up --build
```

Open **http://localhost:5001** (API Swagger: **http://localhost:5000/swagger**).

### Option 2: Windows (.NET 10 + PostgreSQL 18)

```batch
git clone https://github.com/bhnvboy-cell/yukthira.git
cd yukthira\YuktiraERP
init-db.bat
start.bat
```

*(Server and database helper scripts are also available in `YuktiraERP/scripts/`: `install-db.bat`, `server.bat`, `integration.bat`.)*

### Option 3: Linux / macOS (.NET 10 + PostgreSQL 18)

```bash
git clone https://github.com/bhnvboy-cell/yukthira.git
cd yukthira/YuktiraERP

# 1. Create the database once (migrations 001–104 and seed run automatically)
createdb yuktira_erp

# 2. Run API (:5000) and Web UI (:5001) in two terminals
dotnet run --project src/YuktiraERP.Api -- --environment Development
dotnet run --project src/YuktiraERP.Web -- --environment Development
```

### Default Login & First-Run Security

- **URL:** `http://localhost:5001` | **Client:** `1000`
- **Development / Demo accounts:** `superadmin`, `admin`, `manager`, `user`, `readonly` — initial password `yuktira123` (you will be prompted to change it on first login unless `YUKTIRA_DEMO_MODE=true`).
- **Production deployments:** YuktiraERP generates a one-time cryptographically random initial password printed once to stdout at seed time and enforces password change on first login. Always configure `Jwt__Secret`, `Encryption__Key`, and `ConnectionStrings__YuktiraDb` via environment variables or a secret manager.

---

## Documentation

| Document | Contents |
|---|---|
| [Modules, MES & Screenshots](docs/modules-and-screenshots.md) | 36-module overview, MESA-11 MES, 172 T-codes, enterprise forms, and UI screenshots |
| [Detailed Architecture & Deployment](docs/architecture-detailed.md) | Repository structure, architecture diagrams, monitoring/logging, and deployment topologies |
| [Architecture Overview](docs/architecture.md) | Core tech stack, modular monolith patterns, and scalability |
| [API Reference](docs/api-reference.md) & [API Examples](docs/api-examples.md) | REST endpoints, GraphQL/OData, curl examples, webhooks, and EDI integration |
| [Setup, Config, Testing & Operations](docs/configuration-and-operations.md) | Installation, `appsettings` reference, testing guide, backup/DR, troubleshooting, and historical benchmarks |
| [User Guide](docs/user-guide.md) | End-user workflows across all modules and transaction codes |
| [Feature Matrix](docs/feature-matrix.md) | Enterprise capability coverage and ERP comparison |
| [Security](docs/security.md) & [Threat Model](docs/threat-model.md) | RBAC/SoD, position authority, EAM firefighter access, encryption, and threat model |
| [HA & Disaster Recovery](docs/ha-dr.md) | Patroni/Helm HA setup, WAL PITR, and bare-metal guide ([docs/server-install.txt](docs/server-install.txt)) |
| [Domain Deep Dives](docs/finance-depth.md) | [Finance](docs/finance-depth.md) · [Sales & Procurement](docs/sales-procurement.md) · [Manufacturing & Logistics](docs/manufacturing-logistics.md) · [HR, CRM & Analytics](docs/hr-crm-analytics.md) · [Extensibility](docs/platform-extensibility.md) |
| [SAP Migration](docs/migration-from-sap.md) & [Performance](docs/performance.md) | Migration cockpit guide and k6 load-testing suite *(note: benchmarks in ops docs are historical dev-hardware numbers, not yet re-run on PostgreSQL 18)* |
| [Changelog](CHANGELOG.md) & [Version History](docs/version-history.md) | Full release history (`1.0.0`–`3.2.3`) and product roadmap |

---

## Known Limitations

- **Live PostgreSQL test:** The SQL migration integration test is skipped unless `YUKTIRA_MIGRATION_TEST_CONNECTION` is set.
- **Stock balance projection:** All stock mutations route through the canonical append-only `StockLedgerService`; `yuktira_mm.stock_balances` remains as a reconcilable projection for read compatibility.
- **Performance benchmarks:** Numbers in [docs/configuration-and-operations.md](docs/configuration-and-operations.md#performance-benchmarks) are historical dev-hardware figures (originally measured on PostgreSQL 16) and have not yet been re-run on PostgreSQL 18.

---

## Community & Contributing

- **Security vulnerabilities:** See [SECURITY.md](SECURITY.md) (please report privately via GitHub Private Vulnerability Reporting).
- **Contributing:** See [CONTRIBUTING.md](CONTRIBUTING.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).

---

## License

MIT License — see [LICENSE](LICENSE) for details.

### Trademark Disclaimer

YuktiraERP is an independent product of NR LABS. **SAP**, **S/4HANA**, **HANA**, **Fiori**, **MESA-11**, **OPC UA**, **ISA-18.2**, **GS1**, **EPCIS**, **ZATCA**, **PEPPOL**, **GST**, and other marks are the property of their respective owners. References to SAP transaction codes, movement types, table keys (e.g., OBYC, VKOA), and industry standards are used solely for functional comparison and interoperability; YuktiraERP is not affiliated with, endorsed by, or certified by SAP SE or any other trademark holder.
