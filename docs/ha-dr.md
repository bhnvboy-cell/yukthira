# YuktiraERP — High Availability, Disaster Recovery & Zero-Downtime Upgrades (Phase 2)

## 1. High-Availability Topologies
- **Docker Compose HA** ([docker-compose.ha.yml](file:///c:/my%20projects/yuktira3/YuktiraERP/scripts/docker-compose.ha.yml) + [nginx-ha.conf](file:///c:/my%20projects/yuktira3/YuktiraERP/scripts/nginx-ha.conf)):
  - PostgreSQL 18 primary (`wal_level=replica`, `archive_mode=on`) + streaming replica + PgBouncer (`transaction` pooling).
  - 2+ API and Web replicas behind `nginx-lb` with `/health` readiness gates and `X-Correlation-Id` propagation.
  - Launch: `POSTGRES_PASSWORD=... JWT_SECRET=... ENCRYPTION_KEY=... docker compose -f YuktiraERP/scripts/docker-compose.ha.yml up -d`
- **Kubernetes Helm Chart** ([deploy/helm/yuktira/](file:///c:/my%20projects/yuktira3/deploy/helm/yuktira/Chart.yaml)):
  - Includes API & Web Deployments with `/health` liveness/readiness probes, `HorizontalPodAutoscaler` (2–10 replicas at 75% CPU), `PodDisruptionBudget` (`minAvailable: 1`), and resource requests/limits.

## 2. Backup, WAL Point-in-Time Recovery (PITR) & Honest RPO/RTO
| Scenario | Mechanism | Honest RPO Target | Honest RTO Target |
|---|---|---|---|
| Daily snapshot restore | `scripts/backup.ps1` + `scripts/restore.ps1` | Up to 24 hours | 15–30 minutes |
| WAL Point-in-Time Recovery | Continuous WAL archiving + `scripts/pitr-restore.ps1` / `.sh` | Seconds–5 minutes (per WAL segment) | 20–45 minutes |
| Automated backup verification | `scripts/verify-backup.ps1` (scratch DB restore + SHA-256 + row count) | Verified daily | — |

## 3. Zero-Downtime Upgrade Guide (Expand / Contract)
1. **Expand**: Apply backward-compatible SQL migrations (`IF NOT EXISTS` / nullable columns) *before* rolling app pods.
2. **Rolling Restart**: Deploy new API/Web replicas (`maxUnavailable: 0`, gated on `/health` readiness).
3. **Contract**: Only drop deprecated columns/tables in a subsequent release after all old replicas are drained.

## 4. Observability & Transport Management
- **Correlation IDs**: `CorrelationIdMiddleware` propagates `X-Correlation-Id` across API, Web, and Serilog logs.
- **Dashboards & Alerts**: Import [grafana-yuktira-dashboard.json](file:///c:/my%20projects/yuktira3/deploy/observability/grafana-yuktira-dashboard.json) and [prometheus-alerts.yml](file:///c:/my%20projects/yuktira3/deploy/observability/prometheus-alerts.yml).
- **SAP STMS-Style Transport**: `POST /api/v1/transport/export`, `import/dry-run`, `import/apply`, and `{id}/rollback` move signed configuration packages across `DEV` → `QA` → `PROD`.
