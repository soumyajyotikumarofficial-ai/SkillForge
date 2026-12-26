using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261024100000_BackfillRecruiterCredentials")]
public partial class BackfillRecruiterCredentials : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO "AccountCredentials" ("Username", "Email", "PasswordHash", "Role", "CreatedAt")
            SELECT
                COALESCE(NULLIF(trim(u."Username"), ''), split_part(lower(trim(u."Email")), '@', 1)),
                lower(trim(u."Email")),
                u."PasswordHash",
                'Recruiter',
                u."CreatedAt"::timestamptz
            FROM "Users" AS u
            WHERE lower(u."Role") = 'recruiter'
              AND NULLIF(trim(u."Email"), '') IS NOT NULL
            ON CONFLICT DO NOTHING;

            UPDATE "Recruiters" AS r
            SET "CredentialId" = ac."Id"
            FROM "AccountCredentials" AS ac
            WHERE lower(trim(r."Email")) = lower(ac."Email")
              AND ac."Role" = 'Recruiter'
              AND r."CredentialId" IS NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
