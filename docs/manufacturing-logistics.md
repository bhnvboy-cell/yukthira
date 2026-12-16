# Phase 6 — Manufacturing, Costing & Logistics

## Implemented Capabilities

1. **Product Costing & Period-End Settlement**:
   - Standard cost estimate (`MaterialCost + LaborAndOverheadCost - CoProductCredit`), variance split (price, usage, lot-size, scrap), WIP tracking, and balanced FI settlement (`POST /api/v1/mfg/costing/rollup-settle`).
2. **Variant Configuration & Light PLM**:
   - `VariantClassEntity` for class/characteristic/dependency rules and `EngineeringChangeOrderEntity` (`ECR_Draft` → `ECO_Approved` → `Released`) with BOM/routing versioning and effectivity dates.
3. **Kanban & Serialization / EPCIS 2.0**:
   - `KanbanControlCycleEntity` replenishment signal transitions (`POST /api/v1/mfg/kanban/{cycleId}/trigger`).
   - GS1 SSCC-18 mod-10 check-digit generation (`GET /api/v1/mfg/serialization/sscc`) and EPCIS 2.0 JSON-LD track-and-trace event recording (`POST /api/v1/mfg/serialization/epcis2`).
4. **Transportation Management & S&OP Demand Planning**:
   - `FreightOrderEntity` for shipment/carrier/route/freight cost tracking (`POST /api/v1/mfg/tms/freight-orders`).
   - `DemandPlanEntity` for statistical baseline + manual override → consensus demand + MRP publish (`POST /api/v1/mfg/sop/demand-plans`).
5. **MES Outbox Idempotency**:
   - `POST /api/v1/mfg/mes/outbox-ingest` deduplicates MES confirmations, goods movements, quality results, and genealogy events using `TenantId + IdempotencyKey`.

## Known Limitations
- Multi-level BOM recursive roll-up uses aggregated material/labor inputs on the estimate endpoint; full recursive explosion integrates with `BomEntity` in production routing setups.
- RFID hardware readers connect via the MES Edge Gateway plugin; core API provides GS1 SSCC-18 and EPCIS 2.0 JSON-LD payloads.
