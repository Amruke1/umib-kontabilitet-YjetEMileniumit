using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniERP.Data;

namespace MiniERP.Api.Data.AuthMigrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261228160000_AddVat")]
public sealed class AddVat : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("VatNumber", "business_profile",
            schema: "auth", type: "character varying(50)", nullable: true);
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE tenant text;
            BEGIN
              FOR tenant IN SELECT nspname FROM pg_namespace
                WHERE nspname = 'erp' OR nspname ~ '^workspace_[0-9a-f]{32}$'
              LOOP
                IF to_regclass(format('%I.document_lines',tenant)) IS NOT NULL THEN
                  EXECUTE format('ALTER TABLE %I.document_lines ADD COLUMN IF NOT EXISTS "VatRate" integer NOT NULL DEFAULT 0 CHECK ("VatRate" IN (0,8,18))',tenant);
                  EXECUTE format('ALTER TABLE %I.documents ADD COLUMN IF NOT EXISTS "VatNumber" varchar(50)',tenant);
                END IF;
              END LOOP;
            END $migration$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve VAT history. Restore a verified backup to roll back.");
}
