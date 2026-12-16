## Summary
<!-- Describe what this PR changes and why. -->

Fixes #(issue)

## Type of Change
- [ ] Bug fix (non-breaking change fixing an issue)
- [ ] New feature (non-breaking change adding functionality)
- [ ] Breaking change (documented compatibility / migration notes below)
- [ ] Documentation / CI / Refactor

## Verification
- [ ] `dotnet build YuktiraERP/YuktiraERP.sln -c Debug` succeeds with no new warnings
- [ ] `dotnet test YuktiraERP/YuktiraERP.sln -c Debug` passes (paste exact pass/skip/fail counts below)
- [ ] Added/updated unit or integration tests covering the change
- [ ] Schema changes include an idempotent numbered script in `YuktiraERP/database/scripts/`
- [ ] Updated `CHANGELOG.md` and `docs/` where applicable

### Test Output Summary
```text
Passed:   | Failed:   | Skipped:
```

## Security & Multi-Tenancy Checklist
- [ ] All tenant-scoped queries use the authenticated `TenantId` (no untrusted header trust)
- [ ] New endpoints enforce authentication and `[RequireAuthority]` / RBAC server-side
- [ ] No secrets, tokens, or local configuration values committed
