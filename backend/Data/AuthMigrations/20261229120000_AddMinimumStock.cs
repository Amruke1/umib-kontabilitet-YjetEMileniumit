using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniERP.Data;

namespace MiniERP.Api.Data.AuthMigrations;

// Update all existing business schemas. New workspaces use the updated erp.sql directly.
[DbContext(typeof(AuthDbContext))]
[Migration("20261229120000_AddMinimumStock")]
public sealed class AddMinimumStock : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $migration$
        DECLARE tenant text;
        BEGIN
            FOR tenant IN SELECT nspname FROM pg_namespace
                WHERE nspname = 'erp' OR nspname ~ '^workspace_[0-9a-f]{32}$'
            LOOP
                IF to_regclass(format('%I.products', tenant)) IS NULL THEN CONTINUE; END IF;
                EXECUTE format('ALTER TABLE %I.products ADD COLUMN IF NOT EXISTS "MinimumStock" numeric(18,4) NOT NULL DEFAULT 0 CHECK ("MinimumStock" >= 0 AND "MinimumStock" <= 9999999999.9999)', tenant);
            END LOOP;
        END $migration$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve configured stock thresholds; restore a verified backup to roll back.");
}
