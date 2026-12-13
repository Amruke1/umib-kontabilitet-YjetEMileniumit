using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniERP.Api.Data.AuthMigrations;

public partial class AddBusinessProfile : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "business_profile", schema: "auth",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                RegistrationNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_business_profile", value => value.Id);
                table.CheckConstraint("business_profile_single_installation", "\"Id\" = 1");
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "business_profile", schema: "auth");
}
