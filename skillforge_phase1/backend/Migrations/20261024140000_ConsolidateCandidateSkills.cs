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
            WITH skills AS (
                SELECT "CandidateId", trim(part) AS skill
                FROM "CandidateSkills"
                CROSS JOIN LATERAL unnest(string_to_array(replace("SkillName", '|', ','), ',')) AS parts(part)
                UNION
                SELECT "CandidateId", trim(part)
                FROM "Candidates"
                CROSS JOIN LATERAL unnest(string_to_array(replace("SkillsList", '|', ','), ',')) AS parts(part)
            ), merged AS (
                SELECT "CandidateId", string_agg(skill, ', ' ORDER BY skill) AS names
                FROM skills WHERE skill <> '' GROUP BY "CandidateId"
            )
            UPDATE "Candidates" c SET "SkillsList" = merged.names
            FROM merged WHERE merged."CandidateId" = c."CandidateId"
              AND c."SkillsList" IS DISTINCT FROM merged.names
              AND EXISTS (SELECT 1 FROM "CandidateSkills" l WHERE l."CandidateId" = c."CandidateId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
