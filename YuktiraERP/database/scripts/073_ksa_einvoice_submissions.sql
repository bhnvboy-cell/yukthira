-- 073_ksa_einvoice_submissions.sql
-- Wave 1D (KSA): persisted ZATCA Phase 1 QR + deterministic submission-hash lifecycle.
-- Phase 2 CSID clearance/cryptographic stamping is intentionally out of scope (see plan §0).
-- Rollback:
--   DROP TABLE IF EXISTS tax."EInvoiceSubmissions";

CREATE SCHEMA IF NOT EXISTS tax;

CREATE TABLE IF NOT EXISTS tax."EInvoiceSubmissions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "InvoiceNumber" varchar(60) NOT NULL DEFAULT '',
    "InvoiceUuid" varchar(40) NOT NULL DEFAULT '',
    "CountryCode" varchar(3) NOT NULL DEFAULT 'SA',
    "Standard" varchar(40) NOT NULL DEFAULT '',
    "SellerName" varchar(200) NOT NULL DEFAULT '',
    "SellerTaxId" varchar(40) NOT NULL DEFAULT '',
    "BuyerName" varchar(200) NOT NULL DEFAULT '',
    "BuyerTaxId" varchar(40) NOT NULL DEFAULT '',
    "Currency" varchar(3) NOT NULL DEFAULT 'SAR',
    "NetAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "TaxRate" numeric(9,4) NOT NULL DEFAULT 0,
    "TaxAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "TotalAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "QrBase64" text NOT NULL DEFAULT '',
    "InvoiceHash" varchar(64) NOT NULL DEFAULT '',
    "Status" varchar(20) NOT NULL DEFAULT 'DRAFT',
    "SubmittedAtUtc" timestamptz NULL,
    "ResponseJson" text NOT NULL DEFAULT '{}',
    "Version" integer NOT NULL DEFAULT 1
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_einvoice_submissions_tenant_invoice
    ON tax."EInvoiceSubmissions" ("TenantId", "InvoiceNumber");
CREATE INDEX IF NOT EXISTS ix_einvoice_submissions_tenant_status
    ON tax."EInvoiceSubmissions" ("TenantId", "Status");

ALTER TABLE tax."EInvoiceSubmissions" ENABLE ROW LEVEL SECURITY;
ALTER TABLE tax."EInvoiceSubmissions" FORCE ROW LEVEL SECURITY;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_policies
        WHERE schemaname = 'tax'
          AND tablename = 'EInvoiceSubmissions'
          AND policyname = 'tenant_isolation_einvoicesubmissions'
    ) THEN
        CREATE POLICY tenant_isolation_einvoicesubmissions ON tax."EInvoiceSubmissions"
            USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL
                   OR "TenantId" = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
            WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL
                   OR "TenantId" = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
