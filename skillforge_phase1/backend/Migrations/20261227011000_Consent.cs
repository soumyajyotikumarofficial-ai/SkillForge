using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261227011000_Consent")]
public class Consent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$
        BEGIN
            IF EXISTS (SELECT FROM information_schema.columns WHERE table_schema=current_schema()
                       AND table_name='Recruiters' AND column_name='PasswordHash') THEN
                ALTER TABLE "Recruiters" ALTER COLUMN "PasswordHash" DROP NOT NULL;
            END IF;
        END $$;
        ALTER TABLE "Candidates" ADD "Discoverable" boolean NOT NULL DEFAULT false;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException();
}
