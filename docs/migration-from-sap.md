# Migration Guide from SAP (ECC / S/4HANA / Business One)

| SAP Concept / T-Code | YuktiraERP Equivalent | API / Table |
| --- | --- | --- |
| Company Code / Plant (`OX02`) | `OrgStructureEntity` | `/api/fi/org-structure` |
| Automatic Account Determination (`OBYC` / `VKOA`) | `AccountDeterminationRuleEntity` | `/api/fi/account-determination` |
| Parallel Ledgers (`0L`/`2L`) | `LedgerGroupEntity` & `LedgerPostingEntity` | `/api/v1/fi/ledgers` |
| AR Dunning (`F150`) & AP Payment Run (`F110`) | Automated Dunning & Batch Payment / SEPA `pain.001` | `/api/fi/dunning`, `/api/v1/fi/treasury/sepa-pain001` |
| Credit Management (`OVA8`) | Hard Credit-Hold Gate | `SalesController` / `FinanceController` |
| Transport Management (`STMS`) | Signed JSON Transport Packages (`DEV→QA→PROD`) | `/api/v1/admin/transports` |
| Authorization Objects (`SU01`/`PFCG`) | `OrgAuthorizationRuleEntity` + Field Masking | `/api/v1/security/org-rules` |

## Data Migration Steps
1. Export Master Data (Materials, Vendors, Customers, GL Balances) to CSV/JSON.
2. Map columns using `DataSyncService` templates (see `data/demo/*.json` for schema examples).
3. Validate Trial Balance (`ΣDebit == ΣCredit`) in a cloned Sandbox tenant before PROD cutover.
