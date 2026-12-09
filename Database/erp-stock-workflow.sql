-- Apply after erp.sql. Existing documents keep their current IDs and status.
BEGIN;

ALTER TABLE erp.documents ADD COLUMN "RequestId" uuid;
CREATE UNIQUE INDEX documents_request_id_key ON erp.documents ("RequestId");

COMMIT;
