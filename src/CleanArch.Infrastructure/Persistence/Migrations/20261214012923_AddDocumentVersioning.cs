using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArch.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentVersioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Documents_ConnectorId_ExternalId",
                table: "Documents");

            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "Documents",
                type: "bit",
                nullable: false,
                defaultValue: true); // tài liệu đã có đều là phiên bản hiện hành

            migrationBuilder.AddColumn<long>(
                name: "PreviousVersionId",
                table: "Documents",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Documents",
                type: "int",
                nullable: false,
                defaultValue: 1); // tài liệu đã có là phiên bản 1

            migrationBuilder.CreateIndex(
                name: "IX_Documents_ConnectorId_ExternalId",
                table: "Documents",
                columns: new[] { "ConnectorId", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL AND [IsCurrent] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_PreviousVersionId",
                table: "Documents",
                column: "PreviousVersionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Documents_Documents_PreviousVersionId",
                table: "Documents",
                column: "PreviousVersionId",
                principalTable: "Documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Documents_Documents_PreviousVersionId",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_Documents_ConnectorId_ExternalId",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_Documents_PreviousVersionId",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PreviousVersionId",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Documents");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_ConnectorId_ExternalId",
                table: "Documents",
                columns: new[] { "ConnectorId", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");
        }
    }
}
