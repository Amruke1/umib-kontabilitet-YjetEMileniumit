using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniERP.Data;

namespace MiniERP.Api.Data.AuthMigrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261228170000_AddInvoiceSellerSnapshots")]
public sealed class AddInvoiceSellerSnapshots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE
              tenant text;
              workspace uuid;
            BEGIN
              FOR tenant IN SELECT nspname FROM pg_namespace
                WHERE nspname = 'erp' OR nspname ~ '^workspace_[0-9a-f]{32}$'
              LOOP
                IF to_regclass(format('%I.documents', tenant)) IS NULL THEN CONTINUE; END IF;
                workspace := CASE WHEN tenant = 'erp' THEN '00000000-0000-0000-0000-000000000000'::uuid
                                  ELSE substring(tenant from 11)::uuid END;
                EXECUTE format('ALTER TABLE %I.documents ADD COLUMN IF NOT EXISTS "SellerSnapshot" jsonb', tenant);
                EXECUTE format($sql$
                    UPDATE %I.documents AS d
                    SET "SellerSnapshot" = jsonb_build_object(
                      'name', b."Name", 'registrationNumber', b."RegistrationNumber",
                      'email', b."Email", 'phone', b."Phone", 'address', b."Address",
                      'reconstructed', true)
                    FROM auth.business_profile AS b
                    WHERE b."WorkspaceId" = $1 AND d."Kind" = 'sale' AND d."Status" = 'posted'
                      AND d."SellerSnapshot" IS NULL
                    $sql$, tenant) USING workspace;
              END LOOP;
            END $migration$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve invoice seller history. Restore a verified backup to roll back.");
}
