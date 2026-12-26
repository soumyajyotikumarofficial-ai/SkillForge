using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261024090000_AddProjectRoleMatchingDetails")]
public partial class AddProjectRoleMatchingDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TechStack",
            table: "ProjectHiringRequests",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "TeamRole",
            table: "CandidateShortlists",
            type: "text",
            nullable: false,
            defaultValue: "");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "TechStack", table: "ProjectHiringRequests");
        migrationBuilder.DropColumn(name: "TeamRole", table: "CandidateShortlists");
    }
}