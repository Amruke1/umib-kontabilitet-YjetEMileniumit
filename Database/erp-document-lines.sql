-- Phase 1: normalize legacy document snapshots. Run once after erp-stock-workflow.sql.
-- Stop old API writers and back up the database before applying.
BEGIN;
LOCK TABLE erp.documents IN ACCESS EXCLUSIVE MODE;

ALTER TABLE erp.documents ADD COLUMN IF NOT EXISTS "VatNumber" varchar(50);
ALTER TABLE erp.documents ADD COLUMN IF NOT EXISTS "SellerSnapshot" jsonb;
CREATE TABLE erp.document_lines (
    "VatRate" integer NOT NULL DEFAULT 0 CHECK ("VatRate" IN (0,8,18)),
    "DocumentId" integer NOT NULL REFERENCES erp.documents("Id") ON DELETE RESTRICT,
    "LineNumber" integer NOT NULL CHECK ("LineNumber" BETWEEN 1 AND 40),
    "ProductId" integer NOT NULL REFERENCES erp.products("Id") ON DELETE RESTRICT,
    "Sku" varchar(50) NOT NULL CHECK (btrim("Sku") <> ''),
    "Name" varchar(150) NOT NULL CHECK (btrim("Name") <> ''),
    "Quantity" numeric(18,4) NOT NULL CHECK ("Quantity" > 0 AND "Quantity" <= 1000000),
    "UnitPrice" numeric(18,4) NOT NULL CHECK ("UnitPrice" > 0 AND "UnitPrice" < 10000000000),
    "Amount" numeric(18,4) NOT NULL CHECK ("Amount" >= 0.01 AND "Amount" = round("Quantity" * "UnitPrice", 2)),
    PRIMARY KEY ("DocumentId", "LineNumber"),
    UNIQUE ("DocumentId", "ProductId")
);
CREATE INDEX document_lines_product_idx ON erp.document_lines("ProductId");

-- Validate before coercing numeric values into fixed-precision columns.
-- Invalid JSON, missing products, duplicate items or inconsistent totals abort the migration.
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM erp.documents WHERE jsonb_typeof("LinesJson"::jsonb) IS DISTINCT FROM 'array') THEN
        RAISE EXCEPTION 'Document lines must be JSON arrays';
    END IF;
    IF EXISTS (SELECT 1 FROM erp.documents WHERE jsonb_array_length("LinesJson"::jsonb) NOT BETWEEN 1 AND 40 OR "Vat" <> 0) THEN
        RAISE EXCEPTION 'Unsupported legacy document (line count or VAT)';
    END IF;
    IF EXISTS (
        SELECT 1 FROM erp.documents d
        CROSS JOIN LATERAL jsonb_array_elements(d."LinesJson"::jsonb) j(item)
        WHERE jsonb_typeof(item) IS DISTINCT FROM 'object'
           OR jsonb_typeof(item->'ProductId') IS DISTINCT FROM 'number'
           OR jsonb_typeof(item->'Sku') IS DISTINCT FROM 'string'
           OR jsonb_typeof(item->'Name') IS DISTINCT FROM 'string'
           OR jsonb_typeof(item->'Quantity') IS DISTINCT FROM 'number'
           OR jsonb_typeof(item->'UnitPrice') IS DISTINCT FROM 'number'
           OR jsonb_typeof(item->'Amount') IS DISTINCT FROM 'number'
    ) THEN RAISE EXCEPTION 'Invalid legacy snapshot fields'; END IF;
    IF EXISTS (
        SELECT 1 FROM erp.documents d
        CROSS JOIN LATERAL jsonb_array_elements(d."LinesJson"::jsonb) j(item)
        WHERE (item->>'ProductId')::numeric <> trunc((item->>'ProductId')::numeric)
           OR (item->>'Quantity')::numeric <> round((item->>'Quantity')::numeric, 4)
           OR (item->>'UnitPrice')::numeric <> round((item->>'UnitPrice')::numeric, 4)
           OR (item->>'Amount')::numeric <> round((item->>'Amount')::numeric, 2)
    ) THEN RAISE EXCEPTION 'Legacy snapshot precision mismatch'; END IF;
END $$;

INSERT INTO erp.document_lines ("DocumentId", "LineNumber", "ProductId", "Sku", "Name", "Quantity", "UnitPrice", "Amount")
SELECT d."Id", j.ordinality::integer, (j.item->>'ProductId')::integer,
       j.item->>'Sku', j.item->>'Name', (j.item->>'Quantity')::numeric,
       (j.item->>'UnitPrice')::numeric, (j.item->>'Amount')::numeric
FROM erp.documents d
CROSS JOIN LATERAL jsonb_array_elements(d."LinesJson"::jsonb) WITH ORDINALITY j(item, ordinality);

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM erp.documents d
        CROSS JOIN LATERAL jsonb_array_elements(d."LinesJson"::jsonb) WITH ORDINALITY j(item, ordinality)
        LEFT JOIN erp.document_lines l ON l."DocumentId" = d."Id" AND l."LineNumber" = j.ordinality
        WHERE l."ProductId" IS DISTINCT FROM (j.item->>'ProductId')::integer
           OR l."Sku" IS DISTINCT FROM j.item->>'Sku'
           OR l."Name" IS DISTINCT FROM j.item->>'Name'
           OR l."Quantity" IS DISTINCT FROM (j.item->>'Quantity')::numeric
           OR l."UnitPrice" IS DISTINCT FROM (j.item->>'UnitPrice')::numeric
           OR l."Amount" IS DISTINCT FROM (j.item->>'Amount')::numeric
    ) THEN RAISE EXCEPTION 'Historical line values did not reconcile'; END IF;
    IF EXISTS (
        SELECT 1 FROM erp.documents d
        LEFT JOIN LATERAL (
            SELECT count(*) AS n, sum(l."Amount") AS net
            FROM erp.document_lines l WHERE l."DocumentId" = d."Id"
        ) sums ON true
        WHERE sums.n <> jsonb_array_length(d."LinesJson"::jsonb)
           OR sums.net IS DISTINCT FROM d."Net" OR sums.net IS DISTINCT FROM d."Total"
    ) THEN RAISE EXCEPTION 'Document totals or line counts did not reconcile'; END IF;
END $$;

-- The relational rows are now the only authoritative representation.
ALTER TABLE erp.documents DROP COLUMN "LinesJson";
COMMIT;
