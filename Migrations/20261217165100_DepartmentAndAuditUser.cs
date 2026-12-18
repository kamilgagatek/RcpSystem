using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RcpSystem.Migrations
{
    /// <inheritdoc />
    public partial class DepartmentAndAuditUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ShiftName",
                table: "Shifts",
                newName: "DepartmentName");

            migrationBuilder.AddColumn<string>(
                name: "ChangedBy",
                table: "AuditLogs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChangedBy",
                table: "AuditLogs");

            migrationBuilder.RenameColumn(
                name: "DepartmentName",
                table: "Shifts",
                newName: "ShiftName");
        }
    }
}
