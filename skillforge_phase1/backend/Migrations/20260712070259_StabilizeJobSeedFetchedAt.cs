using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkillForge.API.Migrations
{
    /// <inheritdoc />
    public partial class StabilizeJobSeedFetchedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 1,
                column: "FetchedAtUtc",
                value: "2024-01-01T00:00:00Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 2,
                column: "FetchedAtUtc",
                value: "2024-01-01T00:00:00Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 3,
                column: "FetchedAtUtc",
                value: "2024-01-01T00:00:00Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 4,
                column: "FetchedAtUtc",
                value: "2024-01-01T00:00:00Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 5,
                column: "FetchedAtUtc",
                value: "2024-01-01T00:00:00Z");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 1,
                column: "FetchedAtUtc",
                value: "2026-07-12T07:01:41.8065187Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 2,
                column: "FetchedAtUtc",
                value: "2026-07-12T07:01:41.8070923Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 3,
                column: "FetchedAtUtc",
                value: "2026-07-12T07:01:41.8070998Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 4,
                column: "FetchedAtUtc",
                value: "2026-07-12T07:01:41.8071061Z");

            migrationBuilder.UpdateData(
                table: "Jobs",
                keyColumn: "JobId",
                keyValue: 5,
                column: "FetchedAtUtc",
                value: "2026-07-12T07:01:41.8071122Z");
        }
    }
}
