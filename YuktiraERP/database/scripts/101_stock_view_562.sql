-- Migration 101: stock on-hand view includes movement type 562 (reversal of 561)
-- Recreates the view from 084 with the complete issue-type list. Never edit an
-- applied migration; forward-fix instead. Column names follow the EF model.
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
                '601','641','651','262','552','562','602','642','652'
            ) THEN -"Quantity"
            ELSE "Quantity"
        END
    ) AS quantity
FROM yuktira_mm.stock_movements
WHERE "Status" = 'Posted'
GROUP BY "TenantId", material_code, uom;

COMMENT ON VIEW yuktira_mm.v_stock_on_hand IS
    'On-hand stock derived from append-only movements (H3). Single source of truth; no stored totals.';
