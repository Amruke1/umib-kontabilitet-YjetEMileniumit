using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniERP.Data;

namespace MiniERP.Api.Data.AuthMigrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261229110000_EnforceUniqueGmail")]
public sealed class EnforceUniqueGmail : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION auth.gmail_mailbox(address text) RETURNS text
        LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
        AS $function$
            SELECT CASE
                WHEN lower(split_part(btrim(address), '@', 2)) IN ('gmail.com', 'googlemail.com')
                     AND length(btrim(address)) - length(replace(btrim(address), '@', '')) = 1
                THEN nullif(replace(split_part(lower(split_part(btrim(address), '@', 1)), '+', 1), '.', ''), '')
                ELSE NULL
            END
        $function$;

        CREATE UNIQUE INDEX users_unique_gmail_mailbox
            ON auth.users (auth.gmail_mailbox("UserName"))
            WHERE auth.gmail_mailbox("UserName") IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP INDEX auth.users_unique_gmail_mailbox;
        DROP FUNCTION auth.gmail_mailbox(text);
        """);
}
