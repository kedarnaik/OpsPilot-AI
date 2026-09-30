using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace WarehouseOps.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAnomalies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "anomaly_event",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EquipmentId = table.Column<int>(type: "integer", nullable: false),
                    TelemetryEventId = table.Column<long>(type: "bigint", nullable: true),
                    DetectionMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MetricName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ObservedValue = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    BaselineValue = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    Severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Explanation = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DetectedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_anomaly_event", x => x.Id);
                    table.ForeignKey(
                        name: "FK_anomaly_event_equipment_EquipmentId",
                        column: x => x.EquipmentId,
                        principalTable: "equipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_anomaly_event_telemetry_event_TelemetryEventId",
                        column: x => x.TelemetryEventId,
                        principalTable: "telemetry_event",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_event_EquipmentId_DetectedAtUtc",
                table: "anomaly_event",
                columns: new[] { "EquipmentId", "DetectedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_event_EquipmentId_MetricName_DetectionMethod_Detect~",
                table: "anomaly_event",
                columns: new[] { "EquipmentId", "MetricName", "DetectionMethod", "DetectedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_anomaly_event_TelemetryEventId",
                table: "anomaly_event",
                column: "TelemetryEventId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anomaly_event");
        }
    }
}
