# Release Governance, Artifact Provenance & Compatibility Policy

**Baseline:** YuktiraERP v3.2.0 (.NET 10 / PostgreSQL 18)  
**Scope:** Release promotion (`DEV -> QA -> PROD`), signed build provenance, expand/contract migration compatibility, canary/rollback controls, and support policy templates.

---

## 1. Signed Artifacts & Build Provenance

- Every release build generates a CycloneDX SBOM (`sbom/`) and SHA-256 checksum manifest (`SHA256SUMS.txt`) uploaded with the workflow run.
- Production container images are promoted by immutable **SHA-256 digest** (`@sha256:...`), never mutable `:latest` tags.
- Build provenance attestation (`actions/attest-build-provenance` / Cosign) is required before production promotion so operators can verify image origin back to a specific Git commit and CI run.

## 2. Expand/Contract Migration Compatibility Gate

- Every schema change follows **Expand -> Backfill -> Validate -> Contract**:
  1. **Expand:** additive nullable/defaulted columns, new tables, and non-transactional `CREATE INDEX CONCURRENTLY` scripts.
  2. **Compatibility verification:** `Wave1SchemaPostgresTests.UpgradeFromPreviousVersionAppliesNewMigrationsWithoutDataLoss` proves upgrading from the previous release schema preserves existing data and verifies `public.schema_migrations` checksums.
  3. **Contract:** destructive column/table removal happens only in a subsequent release after all older API/worker binaries are drained and the rollback window has closed.
- **No destructive down-migrations:** rollback reverts application binaries (`deploy/scripts/zero-downtime-upgrade.sh`) while keeping the additive schema intact.

## 3. Staged Promotion (`DEV -> QA -> PROD`) & STMS Transports

- Configuration changes move across environments via signed STMS transport packages (`/api/v1/transport/export`, `/import/dry-run`, `/import/apply`, `/{id}/rollback`).
- Production imports require:
  - Valid HMAC-SHA256 signature,
  - Zero forbidden secret/credential markers,
  - Explicit `ApprovedDiffHash` matching the dry-run output.
- Rollback creates a signed `CompensatingRollback` package rather than deleting audit history.

## 4. Canary, Observability & Rollback Triggers

Roll back immediately via `deploy/scripts/zero-downtime-upgrade.sh` if any of the following occur during rollout:
- 5xx error rate exceeds 1% over 5 minutes,
- p95 latency exceeds 500 ms or p99 exceeds 1,200 ms on interactive endpoints,
- Readiness probe (`/health/ready`) fails,
- Unbalanced GL entry or replication lag breach detected.

## 5. Supported Versions, Deprecation & SLA Policy

| Component | Support Window | Deprecation Notice |
|---|---|---|
| API v1 (`/api/v1/*`) | Current minor + 2 prior minors | Minimum 6 months before removal |
| Plugin SDK (`YuktiraERP.PluginSdk`) | SemVer minor-compatible | Breaking changes only on major version |
| PostgreSQL Engine | PostgreSQL 18.x | Aligned with upstream PG major lifecycle |

> **Honesty notice:** Commercial SLA tiers (response/availability commitments) are policy definitions only and must not be advertised as active guarantees until 24/7 staffing, alerting, and quarterly timed DR drills (`deploy/scripts/dr-pitr-drill.sh`) are operationally evidenced.
