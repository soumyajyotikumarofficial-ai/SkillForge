using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261024150000_BackfillResumeSkillsToCandidateProfile")]
public partial class BackfillResumeSkillsToCandidateProfile : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            WITH profile_skills AS (
                SELECT candidate."CandidateId", candidate_skill.skill
                FROM "Candidates" AS candidate
                CROSS JOIN LATERAL unnest(string_to_array(replace(COALESCE(candidate."SkillsList", ''), '|', ','), ',')) AS candidate_skill(skill)
                WHERE NULLIF(trim(candidate_skill.skill), '') IS NOT NULL

                UNION ALL

                SELECT legacy."CandidateId", legacy_skill.skill
                FROM "CandidateSkills" AS legacy
                CROSS JOIN LATERAL unnest(string_to_array(replace(COALESCE(legacy."SkillName", ''), '|', ','), ',')) AS legacy_skill(skill)
                WHERE NULLIF(trim(legacy_skill.skill), '') IS NOT NULL

                UNION ALL

                SELECT resume."CandidateId", resume_skill.skill
                FROM "CandidateResumes" AS resume
                CROSS JOIN LATERAL jsonb_array_elements_text(
                    CASE
                        WHEN jsonb_typeof(COALESCE(resume."ParsedResumeJson"::jsonb -> 'Skills', resume."ParsedResumeJson"::jsonb -> 'skills')) = 'array'
                        THEN COALESCE(resume."ParsedResumeJson"::jsonb -> 'Skills', resume."ParsedResumeJson"::jsonb -> 'skills')
                        ELSE '[]'::jsonb
                    END
                ) AS resume_skill(skill)
                WHERE NULLIF(trim(resume_skill.skill), '') IS NOT NULL
            ), aggregated AS (
                SELECT "CandidateId", string_agg(DISTINCT trim(skill), ', ' ORDER BY trim(skill)) AS skills
                FROM profile_skills
                GROUP BY "CandidateId"
            )
            UPDATE "Candidates" AS candidate
            SET "SkillsList" = aggregated.skills
            FROM aggregated
            WHERE candidate."CandidateId" = aggregated."CandidateId";

            -- Preserve legacy IDs and proficiency ratings.

            INSERT INTO "CandidateSkills" ("CandidateId", "SkillName", "Proficiency")
            SELECT candidate."CandidateId", candidate."SkillsList", 3
            FROM "Candidates"
            AS candidate
            WHERE NULLIF(trim(candidate."SkillsList"), '') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "CandidateSkills" old WHERE old."CandidateId" = candidate."CandidateId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
