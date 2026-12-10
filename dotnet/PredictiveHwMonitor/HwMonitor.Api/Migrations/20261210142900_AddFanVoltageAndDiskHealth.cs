using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HwMonitor.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFanVoltageAndDiskHealth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "CpuVoltageV",
                table: "TelemetryRecords",
                type: "real",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "FanRpm",
                table: "TelemetryRecords",
                type: "real",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "StorageHealthPercent",
                table: "TelemetryRecords",
                type: "real",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CpuVoltageV",
                table: "TelemetryRecords");

            migrationBuilder.DropColumn(
                name: "FanRpm",
                table: "TelemetryRecords");

            migrationBuilder.DropColumn(
                name: "StorageHealthPercent",
                table: "TelemetryRecords");
        }
    }
}
