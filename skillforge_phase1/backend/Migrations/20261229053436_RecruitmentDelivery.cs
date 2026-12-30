using Microsoft.EntityFrameworkCore.Migrations;

namespace SkillForge.API.Migrations;

public partial class RecruitmentDelivery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "Recruiters" ADD "ApprovedLogo" bytea, ADD "Contact" text, ADD "HiringPreferences" text;
        CREATE UNIQUE INDEX "UX_NormalizedAccountEmail" ON "AccountCredentials" (lower(btrim("Email")));
        UPDATE "AccountCredentials" SET "Email"=lower(btrim("Email"))
          WHERE "Email"<>lower(btrim("Email"));
        ALTER TABLE "AccountCredentials" ALTER COLUMN "Email" SET NOT NULL,
          ADD CONSTRAINT "AccountEmailPresent" CHECK ("Email"=lower(btrim("Email")) AND position('@' in "Email")>1);
        CREATE TABLE "Notices" (
          "Id" text PRIMARY KEY, "RecipientId" integer NOT NULL REFERENCES "AccountCredentials"("Id"),
          "RecruiterId" integer NOT NULL REFERENCES "Recruiters"("Id"),
          "Title" text NOT NULL, "Details" text NOT NULL, "State" text NOT NULL,
          "Attempts" integer NOT NULL, "Created" timestamptz NOT NULL, "Due" timestamptz NOT NULL);
        CREATE INDEX "IX_Notices_RecipientId" ON "Notices" ("RecipientId");
        CREATE INDEX "IX_Notices_RecruiterId" ON "Notices" ("RecruiterId");
        CREATE INDEX "IX_Notices_State_Due" ON "Notices" ("State","Due");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException();
}
