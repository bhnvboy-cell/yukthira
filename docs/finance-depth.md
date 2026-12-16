# Phase 4 — Finance Depth (`FI` / `CO`)

## Implemented Capabilities

1. **Parallel Ledgers (`0L` IFRS, `2L` Local GAAP, `TL` Tax)**:
   - `LedgerGroupEntity` and `LedgerPostingEntity` support multiple accounting principles, currency types (`COMPANY`, `GROUP`, `HARD`), period-close enforcement, and immutable reversal-only corrections (`POST /api/v1/fi/ledgers/reverse`).
   - Double-entry invariant (`ΣDebit == ΣCredit`, single-sided lines, minimum 2 lines) is enforced on every posting.
2. **Bank Statement Import & Auto-Matching**:
   - Supports **MT940**, **CAMT.053 XML**, and **CSV** (`POST /api/v1/fi/bank-statements/import`), matching inflows/outflows against open AR/AP documents with confidence scoring.
3. **Revenue Recognition (IFRS 15 / ASC 606)**:
   - Proportional standalone selling price (SSP) allocation across performance obligations (`PointInTime` / `OverTime`) with deferred revenue tracking (`POST /api/v1/fi/ifrs15/contracts`).
4. **Lease Accounting (IFRS 16)**:
   - Present-value initial ROU asset & lease liability calculation, monthly interest accretion, principal reduction, and ROU depreciation postings (`POST /api/v1/fi/ifrs16/leases`).
5. **Fixed Assets Advanced Lifecycle**:
   - Parallel depreciation areas (`01_IFRS`, `02_TAX`), component additions, impairment loss, revaluation reserve, transfers, and retirements with gain/loss calculation (`POST /api/v1/fi/assets/events`).
6. **Cash & Treasury**:
   - Real-time AR/AP liquidity forecast (`GET /api/v1/fi/treasury/liquidity-forecast`), ISO 20022 SEPA `pain.001.001.03` XML export (`POST /api/v1/fi/treasury/sepa-pain001`), and Positive Pay CSV generation.
7. **Financial Close Cockpit, Consolidation, Statutory & Budgeting**:
   - Dependency-checked close tasks (`POST /api/v1/fi/close-cockpit/{id}/execute`), `ConsolidationRuleEntity` (ownership %, equity/full method, goodwill, minority interest, CTA), VAT/GST return & SAF-T XML export, and multi-version budget commitments.

## Known Limitations
- SAF-T and iXBRL exports provide structured XML headers/summary scaffolds; country-specific full XSD schema validation requires local tax-authority XSD packs.
- CAMT.053 parser handles `<Ntry>` credit/debit entries and `<EndToEndId>`/`<Ustrd>` references; bank-specific extended proprietary codes can be added via profile rules.
