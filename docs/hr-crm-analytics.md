# Phase 7 — HR, CRM & Analytics

## Implemented Capabilities

1. **HR Workforce Depth**:
   - `ShiftRosterEntity` with automated regular/overtime evaluation (`POST /api/v1/phase7/hr/shifts/evaluate`).
   - `ExpenseClaimEntity` (policy + OCR text + reimbursement lifecycle), `OnboardingChecklistEntity`, and `LearningRecordEntity`.
2. **Pluggable Payroll Country Packs (`IPayrollCountryPack`)**:
   - **India (`IN`)**: PF (12%/12%), ESI (0.75%/3.25% threshold), Professional Tax, TDS slab, and bank transfer CSV.
   - **KSA (`SA`)**: GOSI (9.75%/11.75% Saudi national, 2% hazard expat) and WPS SIF-style bank file export (`GET /api/v1/phase7/payroll/bank-file`).
   - **Generic (`GENERIC`)**: Configurable baseline template pack, plus retro-calculation adjustment support.
3. **CRM Marketing Journeys & Omnichannel Hooks**:
   - `MarketingJourneyEntity` (`EMAIL`, `OMNICHANNEL`, `ECOMMERCE_SYNC`) for segmented campaigns and Shopify/WooCommerce sync hooks (`POST /api/v1/phase7/crm/journeys`).
4. **Governed Analytics, OData v4 & Forecast Registry**:
   - `SemanticMetricDefinitionEntity` for governed KPIs & row-level security scope, OData v4 JSON export (`GET /api/v1/phase7/analytics/odata/sales`), and `ForecastModelRegistryEntity` with walk-forward MAE/MAPE backtesting (`POST /api/v1/phase7/analytics/forecast/train`).

## Known Limitations
- Trend forecasting uses deterministic walk-forward backtesting on historical series; `ML.NET` FastTree/LightGBM NuGet packages can be plugged into `IPhase7HrCrmAnalyticsService` when online package restore is enabled.
- E-commerce (Shopify/WooCommerce) webhook ingestion uses the shared integration hub (`Phase 8` connectors).
