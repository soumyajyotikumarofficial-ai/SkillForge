using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261024120000_ConvertSqliteBooleanColumnsToPostgres")]
public partial class ConvertSqliteBooleanColumnsToPostgres : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE \"JobSkills\" ALTER COLUMN \"IsRequired\" TYPE boolean USING \"IsRequired\" <> 0;");
        migrationBuilder.Sql("ALTER TABLE \"CandidateResumes\" ALTER COLUMN \"IsActive\" TYPE boolean USING \"IsActive\" <> 0;");
        migrationBuilder.Sql("ALTER TABLE \"ProjectHiringRequests\" ALTER COLUMN \"TeamBreakdownApproved\" TYPE boolean USING \"TeamBreakdownApproved\" <> 0;");
        migrationBuilder.Sql("ALTER TABLE \"CandidateShortlists\" ALTER COLUMN \"IsSelected\" TYPE boolean USING \"IsSelected\" <> 0;");
        migrationBuilder.Sql("ALTER TABLE \"CandidateShortlists\" ALTER COLUMN \"ContactRevealed\" TYPE boolean USING \"ContactRevealed\" <> 0;");
        migrationBuilder.Sql("ALTER TABLE \"CompanyCareers\" ALTER COLUMN \"ScrapeSupported\" TYPE boolean USING \"ScrapeSupported\" <> 0;");
        migrationBuilder.Sql("ALTER TABLE \"EmailAuditLogs\" ALTER COLUMN \"SendSuccessful\" TYPE boolean USING \"SendSuccessful\" <> 0;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE \"EmailAuditLogs\" ALTER COLUMN \"SendSuccessful\" TYPE integer USING CASE WHEN \"SendSuccessful\" THEN 1 ELSE 0 END;");
        migrationBuilder.Sql("ALTER TABLE \"CompanyCareers\" ALTER COLUMN \"ScrapeSupported\" TYPE integer USING CASE WHEN \"ScrapeSupported\" THEN 1 ELSE 0 END;");
        migrationBuilder.Sql("ALTER TABLE \"CandidateShortlists\" ALTER COLUMN \"ContactRevealed\" TYPE integer USING CASE WHEN \"ContactRevealed\" THEN 1 ELSE 0 END;");
        migrationBuilder.Sql("ALTER TABLE \"CandidateShortlists\" ALTER COLUMN \"IsSelected\" TYPE integer USING CASE WHEN \"IsSelected\" THEN 1 ELSE 0 END;");
        migrationBuilder.Sql("ALTER TABLE \"ProjectHiringRequests\" ALTER COLUMN \"TeamBreakdownApproved\" TYPE integer USING CASE WHEN \"TeamBreakdownApproved\" THEN 1 ELSE 0 END;");
        migrationBuilder.Sql("ALTER TABLE \"CandidateResumes\" ALTER COLUMN \"IsActive\" TYPE integer USING CASE WHEN \"IsActive\" THEN 1 ELSE 0 END;");
        migrationBuilder.Sql("ALTER TABLE \"JobSkills\" ALTER COLUMN \"IsRequired\" TYPE integer USING CASE WHEN \"IsRequired\" THEN 1 ELSE 0 END;");
    }
}
