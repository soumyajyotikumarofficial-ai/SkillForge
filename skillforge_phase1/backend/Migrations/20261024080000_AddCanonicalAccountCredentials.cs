using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SkillForge.API.Migrations
{
    [DbContext(typeof(SkillForge.Data.SkillForgeDbContext))]
    [Migration("20261024080000_AddCanonicalAccountCredentials")]
    public partial class AddCanonicalAccountCredentials : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccountCredentials",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Username = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    Role = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_AccountCredentials", x => x.Id));

            migrationBuilder.AddColumn<int>(name: "CredentialId", table: "Candidates", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "CredentialId", table: "Recruiters", type: "integer", nullable: true);

            migrationBuilder.Sql("""
                INSERT INTO "AccountCredentials" ("Username", "Email", "PasswordHash", "Role", "CreatedAt")
                SELECT u."Username", lower(trim(u."Email")), u."PasswordHash", 'Candidate', u."CreatedAt"::timestamptz
                FROM "Users" AS u
                WHERE lower(u."Role") = 'candidate'
                ON CONFLICT DO NOTHING;

                UPDATE "Candidates" AS c
                SET "CredentialId" = ac."Id"
                FROM "Users" AS u
                JOIN "AccountCredentials" AS ac
                    ON lower(ac."Email") = lower(trim(u."Email"))
                   AND ac."Role" = 'Candidate'
                WHERE c."UserId" = u."UserId"
                  AND lower(u."Role") = 'candidate';
                """);

            migrationBuilder.CreateIndex(name: "IX_AccountCredentials_Email", table: "AccountCredentials", column: "Email", unique: true);
            migrationBuilder.CreateIndex(name: "IX_AccountCredentials_Username", table: "AccountCredentials", column: "Username", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Candidates_CredentialId", table: "Candidates", column: "CredentialId", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Recruiters_CredentialId", table: "Recruiters", column: "CredentialId", unique: true);

            migrationBuilder.AddForeignKey(name: "FK_Candidates_AccountCredentials_CredentialId", table: "Candidates", column: "CredentialId", principalTable: "AccountCredentials", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(name: "FK_Recruiters_AccountCredentials_CredentialId", table: "Recruiters", column: "CredentialId", principalTable: "AccountCredentials", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_Candidates_AccountCredentials_CredentialId", table: "Candidates");
            migrationBuilder.DropForeignKey(name: "FK_Recruiters_AccountCredentials_CredentialId", table: "Recruiters");
            migrationBuilder.DropIndex(name: "IX_Candidates_CredentialId", table: "Candidates");
            migrationBuilder.DropIndex(name: "IX_Recruiters_CredentialId", table: "Recruiters");
            migrationBuilder.DropIndex(name: "IX_AccountCredentials_Email", table: "AccountCredentials");
            migrationBuilder.DropIndex(name: "IX_AccountCredentials_Username", table: "AccountCredentials");
            migrationBuilder.DropColumn(name: "CredentialId", table: "Candidates");
            migrationBuilder.DropColumn(name: "CredentialId", table: "Recruiters");
            migrationBuilder.DropTable(name: "AccountCredentials");
        }
    }
}
