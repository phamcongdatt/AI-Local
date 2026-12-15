using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserPrincipals_UserKey_PrincipalCode",
                table: "UserPrincipals");

            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_UserKey_LastActivityAt",
                table: "ChatSessions");

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                table: "UserPrincipals",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                table: "Documents",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                table: "Connectors",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                table: "ChatSessions",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                table: "AuditLogs",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.CreateTable(
                name: "Tenants",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastModifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "Connectors",
                keyColumn: "Id",
                keyValue: 1L,
                column: "TenantId",
                value: 1L);

            migrationBuilder.InsertData(
                table: "Tenants",
                columns: new[] { "Id", "Code", "CreatedAt", "IsActive", "IsDeleted", "LastModifiedAt", "Name" },
                values: new object[] { 1L, "default", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), true, false, null, "Mặc định" });

            migrationBuilder.CreateIndex(
                name: "IX_UserPrincipals_TenantId_UserKey_PrincipalCode",
                table: "UserPrincipals",
                columns: new[] { "TenantId", "UserKey", "PrincipalCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Documents_TenantId",
                table: "Documents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Connectors_TenantId",
                table: "Connectors",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_TenantId_UserKey_LastActivityAt",
                table: "ChatSessions",
                columns: new[] { "TenantId", "UserKey", "LastActivityAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TenantId",
                table: "AuditLogs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_Code",
                table: "Tenants",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Tenants");

            migrationBuilder.DropIndex(
                name: "IX_UserPrincipals_TenantId_UserKey_PrincipalCode",
                table: "UserPrincipals");

            migrationBuilder.DropIndex(
                name: "IX_Documents_TenantId",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_Connectors_TenantId",
                table: "Connectors");

            migrationBuilder.DropIndex(
                name: "IX_ChatSessions_TenantId_UserKey_LastActivityAt",
                table: "ChatSessions");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_TenantId",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "UserPrincipals");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Connectors");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "ChatSessions");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "AuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_UserPrincipals_UserKey_PrincipalCode",
                table: "UserPrincipals",
                columns: new[] { "UserKey", "PrincipalCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatSessions_UserKey_LastActivityAt",
                table: "ChatSessions",
                columns: new[] { "UserKey", "LastActivityAt" });
        }
    }
}
