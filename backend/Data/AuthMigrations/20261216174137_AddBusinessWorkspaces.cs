using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniERP.Api.Data.AuthMigrations
{
    /// <inheritdoc />
    public partial class AddBusinessWorkspaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_business_profile",
                schema: "auth",
                table: "business_profile");

            migrationBuilder.AddColumn<Guid>(
                name: "WorkspaceId",
                schema: "auth",
                table: "users",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "WorkspaceId",
                schema: "auth",
                table: "business_profile",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "PK_business_profile",
                schema: "auth",
                table: "business_profile",
                column: "WorkspaceId");

            migrationBuilder.CreateIndex(
                name: "IX_users_WorkspaceId",
                schema: "auth",
                table: "users",
                column: "WorkspaceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM auth.users WHERE "WorkspaceId" <> '00000000-0000-0000-0000-000000000000')
                       OR EXISTS (SELECT 1 FROM auth.business_profile WHERE "WorkspaceId" <> '00000000-0000-0000-0000-000000000000') THEN
                        RAISE EXCEPTION 'Cannot remove workspace isolation after businesses have been created';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_users_WorkspaceId",
                schema: "auth",
                table: "users");

            migrationBuilder.DropPrimaryKey(
                name: "PK_business_profile",
                schema: "auth",
                table: "business_profile");

            migrationBuilder.DropColumn(
                name: "WorkspaceId",
                schema: "auth",
                table: "users");

            migrationBuilder.DropColumn(
                name: "WorkspaceId",
                schema: "auth",
                table: "business_profile");

            migrationBuilder.AddPrimaryKey(
                name: "PK_business_profile",
                schema: "auth",
                table: "business_profile",
                column: "Id");
        }
    }
}
