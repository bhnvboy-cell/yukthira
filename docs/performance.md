# YuktiraERP — Scale & Performance Guide (Phase 1)

## 1. Architecture & Scale Optimizations
- **Composite Tenant Indexes & Monthly Partitioning** ([055_phase1_performance_partitioning.sql](file:///c:/my%20projects/yuktira3/YuktiraERP/database/scripts/055_phase1_performance_partitioning.sql)):
  - Composite `(TenantId, Code/Status/Date)` indexes on `MaterialMasters`, `Customers`, `Vendors`, `SalesOrders`, `PurchaseOrders`, `StockBalances`, `GeneralLedgerEntries`, `APEntries`, and `AREntries`.
  - Monthly `RANGE` partitioned tables for high-volume append tables (`journal_lines_partitioned`, `stock_movements_partitioned`, `audit_log_partitioned`).
  - Materialized view `mv_trial_balance_monthly` + `ColumnarJournalCache` (DuckDB/Parquet) for fast reporting over 20M+ GL lines.
- **Caching & Query Hygiene**:
  - `MasterDataCacheService` (Redis via `IDistributedCacheService` with `MemoryCacheFallbackService`) with explicit invalidation for tenant config, permissions, and master data.
  - `.AsNoTracking()` + bounded pagination (`page`/`pageSize`, max 500) on `FinanceController` list endpoints and `[UsePaging(MaxPageSize = 200)]` on GraphQL.

## 2. Target SLA & Benchmark Matrix (PostgreSQL 18)

| Workload | Target | Status / Notes |
|---|---|---|
| Mixed ERP Workload | 500 concurrent VUs, 1,000 req/s, `p95 < 500ms`, `<1%` error rate | Suite ready in `tests/load/yuktira-load.js`; requires dedicated PG 18 host run |
| Large Dataset Seed | 500 tenants, 1M materials, 5M stock movements, 20M journal lines | PostgreSQL binary `COPY` seeder ready in `tests/load/seed/` |
| MRP Run (50k materials) | `< 10s` per plant run | Backed by `mrp_stock_view` + `mrp_open_po_view` |
| Trial Balance (20M GL lines) | `< 500ms` via `mv_trial_balance_monthly` / `ColumnarJournalCache` | Pre-aggregated monthly materialized view + Parquet cache |

> **Honest Note**: Because this development sandbox does not host a live 20M-row PostgreSQL 18 cluster, live throughput numbers (`p50`/`p95`/`p99`, CPU, RAM, DB size) must be recorded on your target PostgreSQL 18 staging hardware using the reproduction steps below.

## 3. Recommended PostgreSQL 18 Settings (16 vCPU / 64 GB RAM / NVMe)
```ini
shared_buffers = 16GB
effective_cache_size = 48GB
work_mem = 64MB
maintenance_work_mem = 2GB
max_connections = 300
random_page_cost = 1.1
```

## 4. Reproduction Steps
1. Apply SQL migration `055_phase1_performance_partitioning.sql`.
2. Seed the scale dataset:
   ```bash
   dotnet run --project tests/load/seed/YuktiraLoadSeed.csproj -- \
     --conn "Host=127.0.0.1;Port=5432;Database=yuktira_erp;Username=postgres;Password=<pw>" \
     --tenants 500 --materials 1000000 --movements 5000000 --journals 20000000
   ```
3. Run the k6 load test:
   ```bash
   k6 run -e BASE_URL=http://localhost:5000 -e USERNAME=superadmin -e PASSWORD=<pw> tests/load/yuktira-load.js
   ```
