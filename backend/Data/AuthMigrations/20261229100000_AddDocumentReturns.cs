using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniERP.Data;

namespace MiniERP.Api.Data.AuthMigrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261229100000_AddDocumentReturns")]
public sealed class AddDocumentReturns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DO $migration$
            DECLARE tenant text;
            BEGIN
                FOR tenant IN SELECT nspname FROM pg_namespace
                    WHERE nspname = 'erp' OR nspname ~ '^workspace_[0-9a-f]{32}$'
                LOOP
                    IF to_regclass(format('%I.documents', tenant)) IS NULL THEN CONTINUE; END IF;
                    EXECUTE replace($ddl$
            """ + FinalWorkflowSchema.Sql + """
                    $ddl$, 'erp.', quote_ident(tenant) || '.');
                END LOOP;
            END $migration$;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve posted credit notes and inventory history.");
}
