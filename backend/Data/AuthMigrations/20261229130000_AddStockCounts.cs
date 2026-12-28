using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniERP.Data;

namespace MiniERP.Api.Data.AuthMigrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261229130000_AddStockCounts")]
public sealed class AddStockCounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE tenant text;
            BEGIN
                FOR tenant IN SELECT nspname FROM pg_namespace
                    WHERE nspname = 'erp' OR nspname ~ '^workspace_[0-9a-f]{32}$'
                LOOP
                    IF to_regclass(format('%I.stock_movements', tenant)) IS NULL THEN CONTINUE; END IF;
                    EXECUTE replace($ddl$
            """ + StockCountSchema.Sql + """
                    $ddl$, 'erp.', quote_ident(tenant) || '.');
                END LOOP;
            END $migration$;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve stock counts and accounting history; restore a verified backup to roll back.");
}
