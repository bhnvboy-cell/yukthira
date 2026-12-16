-- Migration 092: T-code page type (T1)
-- Every T-code declares a page type that drives the required button set.
-- Column matches the EF model (quoted PascalCase). Defensive: skips cleanly
-- when the table does not exist on this database.
-- Schema: yuktira_transaction

DO $$
BEGIN
    IF to_regclass('yuktira_transaction.transaction_codes') IS NULL THEN
        RAISE NOTICE '092_tcode_page_type skipped: transaction_codes does not exist';
        RETURN;
    END IF;

    EXECUTE 'ALTER TABLE yuktira_transaction.transaction_codes ADD COLUMN IF NOT EXISTS "PageType" VARCHAR(40) NOT NULL DEFAULT ''CreateChange''';
END $$;
