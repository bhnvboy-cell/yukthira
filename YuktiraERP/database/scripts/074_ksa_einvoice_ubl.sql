-- ZATCA Phase 2 UBL 2.1 document and hash persisted alongside the submission lifecycle.
ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "UblXml" text NOT NULL DEFAULT '';

ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "UblHash" varchar(64) NOT NULL DEFAULT '';
