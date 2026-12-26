using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations;

[DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
[Migration("20261024130000_ConvertSqliteTimestampColumnsToPostgres")]
public partial class ConvertSqliteTimestampColumnsToPostgres : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            DECLARE
                item record;
                current_type text;
            BEGIN
                FOR item IN
                    SELECT * FROM (VALUES
                        ('Users', 'CreatedAt'),
                        ('Candidates', 'CreatedAt'),
                        ('Candidates', 'UpdatedAt'),
                        ('Jobs', 'CreatedAt'),
                        ('Jobs', 'FetchedAtUtc'),
                        ('Jobs', 'SourceCreatedAt'),
                        ('JobMatches', 'CreatedAt'),
                        ('JobFetchHistories', 'LastSuccessfulFetchUtc'),
                        ('JobFetchHistories', 'CreatedAt'),
                        ('CandidateResumes', 'CreatedAt'),
                        ('CandidateResumes', 'UpdatedAt'),
                        ('Recruiters', 'CreatedAt'),
                        ('CompanyJobRequests', 'CreatedAt'),
                        ('ProjectHiringRequests', 'ProjectDeadline'),
                        ('ProjectHiringRequests', 'CreatedAt'),
                        ('CandidateShortlists', 'EmailSentAt'),
                        ('CandidateShortlists', 'CreatedAt'),
                        ('CompanyCareers', 'CreatedAt'),
                        ('CompanyCareers', 'UpdatedAt'),
                        ('EmailAuditLogs', 'SentAt'),
                        ('EmailAuditLogs', 'OpenedAt'),
                        ('EmailAuditLogs', 'ClickedAt')
                    ) AS timestamp_columns(table_name, column_name)
                LOOP
                    SELECT data_type INTO current_type
                    FROM information_schema.columns
                    WHERE table_schema = current_schema()
                      AND information_schema.columns.table_name = item.table_name
                      AND information_schema.columns.column_name = item.column_name;

                    IF current_type IN ('text', 'character varying') THEN
                        EXECUTE format(
                            'ALTER TABLE %I.%I ALTER COLUMN %I DROP DEFAULT',
                            current_schema(), item.table_name, item.column_name);
                        EXECUTE format(
                            'ALTER TABLE %I.%I ALTER COLUMN %I TYPE timestamp with time zone USING NULLIF(%I::text, '''')::timestamp with time zone',
                            current_schema(), item.table_name, item.column_name, item.column_name);
                    END IF;
                END LOOP;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            DECLARE
                item record;
                current_type text;
            BEGIN
                FOR item IN
                    SELECT * FROM (VALUES
                        ('Users', 'CreatedAt'),
                        ('Candidates', 'CreatedAt'), ('Candidates', 'UpdatedAt'),
                        ('Jobs', 'CreatedAt'), ('Jobs', 'FetchedAtUtc'), ('Jobs', 'SourceCreatedAt'),
                        ('JobMatches', 'CreatedAt'),
                        ('JobFetchHistories', 'LastSuccessfulFetchUtc'), ('JobFetchHistories', 'CreatedAt'),
                        ('CandidateResumes', 'CreatedAt'), ('CandidateResumes', 'UpdatedAt'),
                        ('Recruiters', 'CreatedAt'), ('CompanyJobRequests', 'CreatedAt'),
                        ('ProjectHiringRequests', 'ProjectDeadline'), ('ProjectHiringRequests', 'CreatedAt'),
                        ('CandidateShortlists', 'EmailSentAt'), ('CandidateShortlists', 'CreatedAt'),
                        ('CompanyCareers', 'CreatedAt'), ('CompanyCareers', 'UpdatedAt'),
                        ('EmailAuditLogs', 'SentAt'), ('EmailAuditLogs', 'OpenedAt'), ('EmailAuditLogs', 'ClickedAt')
                    ) AS timestamp_columns(table_name, column_name)
                LOOP
                    SELECT data_type INTO current_type
                    FROM information_schema.columns
                    WHERE table_schema = current_schema()
                      AND information_schema.columns.table_name = item.table_name
                      AND information_schema.columns.column_name = item.column_name;

                    IF current_type = 'timestamp with time zone' THEN
                        EXECUTE format(
                            'ALTER TABLE %I.%I ALTER COLUMN %I TYPE text USING %I::text',
                            current_schema(), item.table_name, item.column_name, item.column_name);
                    END IF;
                END LOOP;
            END $$;
            """);
    }
}
