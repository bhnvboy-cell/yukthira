-- Migration 084: Stock as a view over movements (H3)
-- On-hand is derived from the append-only movement ledger, never a stored total.
-- Column names follow the EF model, including explicitly renamed columns
-- (material_code, uom are snake_case by configuration).
-- Schema: yuktira_mm

CREATE OR REPLACE VIEW yuktira_mm.v_stock_on_hand AS
SELECT
    "TenantId"  AS tenant_id,
    material_code,
    uom,
    SUM(
        CASE
            WHEN "MovementType" IN (
                '201','221','231','241','251','261','281','322','541','551',
                '601','641','651','262','552','602','642','652'
            ) THEN -"Quantity"
            ELSE "Quantity"
        END
    ) AS quantity
FROM yuktira_mm.stock_movements
WHERE "Status" = 'Posted'
GROUP BY "TenantId", material_code, uom;

COMMENT ON VIEW yuktira_mm.v_stock_on_hand IS
    'On-hand stock derived from append-only movements (H3). Single source of truth; no stored totals.';
