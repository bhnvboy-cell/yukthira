# YuktiraERP Load Testing (Phase 1)

## 1. Large Dataset Seed (PostgreSQL 18 `COPY`)
```bash
dotnet run --project tests/load/seed/YuktiraLoadSeed.csproj -- \
  --conn "Host=127.0.0.1;Port=5432;Database=yuktira_erp;Username=postgres;Password=<pw>" \
  --tenants 500 --materials 1000000 --movements 5000000 --journals 20000000
```

## 2. k6 Mixed Workload (500 VUs, 1,000 req/s target)
```bash
k6 run \
  -e BASE_URL=http://localhost:5000 \
  -e LOADTEST_ENVIRONMENT=local \
  -e LOADTEST_ACKNOWLEDGE=1 \
  -e TENANT_CREDENTIALS_JSON="$TENANT_CREDENTIALS_JSON" \
  tests/load/yuktira-load.js
```

`TENANT_CREDENTIALS_JSON` must be injected from a secret-managed fixture and contain at least two distinct test tenants. Each entry has `tenantId`, `clientNumber`, `userId`, and `password`. The script rejects missing credentials and targets not explicitly marked `local`, `ci`, or `staging`; never use production accounts or a production URL.
