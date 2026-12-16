-- 077_sales_order_tax_amounts.sql
-- Persist engine-computed output tax alongside net sales-order amounts so the
-- condition pricing result (incl. tax conditions such as MWST) flows into live orders.
-- Rollback (forward corrective only; never drop tenant data automatically):
--   ALTER TABLE IF EXISTS "SalesOrders" DROP COLUMN IF EXISTS "TaxAmount";
--   ALTER TABLE IF EXISTS "SalesOrders" DROP COLUMN IF EXISTS "GrossAmount";
--   ALTER TABLE IF EXISTS "SalesOrderLines" DROP COLUMN IF EXISTS "TaxAmount";
--   ALTER TABLE IF EXISTS "SalesOrderLines" DROP COLUMN IF EXISTS "GrossAmount";

ALTER TABLE IF EXISTS "SalesOrders"
    ADD COLUMN IF NOT EXISTS "TaxAmount" numeric(18,2) NOT NULL DEFAULT 0;

ALTER TABLE IF EXISTS "SalesOrders"
    ADD COLUMN IF NOT EXISTS "GrossAmount" numeric(18,2) NOT NULL DEFAULT 0;

ALTER TABLE IF EXISTS "SalesOrderLines"
    ADD COLUMN IF NOT EXISTS "TaxAmount" numeric(18,2) NOT NULL DEFAULT 0;

ALTER TABLE IF EXISTS "SalesOrderLines"
    ADD COLUMN IF NOT EXISTS "GrossAmount" numeric(18,2) NOT NULL DEFAULT 0;
