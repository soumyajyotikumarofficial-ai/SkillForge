using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261024140000_ConsolidateCandidateSkills")]
public partial class ConsolidateCandidateSkills : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE "Candidates" AS candidate
            SET "SkillsList" = COALESCE(
                NULLIF(trim(candidate."SkillsList"), ''),
                COALESCE(skill_rows.skills, '')
            )
            FROM (
                SELECT "CandidateId", string_agg(DISTINCT trim("SkillName"), ', ' ORDER BY trim("SkillName")) AS skills
                FROM "CandidateSkills"
                WHERE NULLIF(trim("SkillName"), '') IS NOT NULL
                GROUP BY "CandidateId"
            ) AS skill_rows
            WHERE candidate."CandidateId" = skill_rows."CandidateId"
              AND NULLIF(trim(candidate."SkillsList"), '') IS NULL;

            DELETE FROM "CandidateSkills";
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
