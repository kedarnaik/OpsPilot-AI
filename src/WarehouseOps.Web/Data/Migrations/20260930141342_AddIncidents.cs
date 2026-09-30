using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace WarehouseOps.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "incident",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EquipmentId = table.Column<int>(type: "integer", nullable: false),
                    AnomalyEventId = table.Column<long>(type: "bigint", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AcknowledgedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolutionNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OccurrenceCount = table.Column<int>(type: "integer", nullable: false),
                    LastOccurrenceAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                    // xmin is a PostgreSQL system column used as concurrency token; it must not be created.
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident", x => x.Id);
                    table.ForeignKey(
                        name: "FK_incident_anomaly_event_AnomalyEventId",
                        column: x => x.AnomalyEventId,
                        principalTable: "anomaly_event",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_incident_equipment_EquipmentId",
                        column: x => x.EquipmentId,
                        principalTable: "equipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incident_activity",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<long>(type: "bigint", nullable: false),
                    ActionType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Actor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FromStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ToStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    TimestampUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_activity", x => x.Id);
                    table.ForeignKey(
                        name: "FK_incident_activity_incident_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "incident",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_incident_AnomalyEventId",
                table: "incident",
                column: "AnomalyEventId");

            migrationBuilder.CreateIndex(
                name: "IX_incident_CreatedAtUtc",
                table: "incident",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_incident_EquipmentId_Status",
                table: "incident",
                columns: new[] { "EquipmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_incident_Status",
                table: "incident",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_incident_activity_IncidentId_TimestampUtc",
                table: "incident_activity",
                columns: new[] { "IncidentId", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_incident_activity_TimestampUtc",
                table: "incident_activity",
                column: "TimestampUtc");

            // Append-only audit trail: reject any UPDATE or DELETE on incident_activity.
            migrationBuilder.Sql(@"
CREATE FUNCTION incident_activity_append_only() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION 'incident_activity is append-only (% not allowed)', TG_OP;
END;
$$ LANGUAGE plpgsql;");
            migrationBuilder.Sql(@"
CREATE TRIGGER trg_incident_activity_append_only
BEFORE UPDATE OR DELETE ON incident_activity
FOR EACH ROW EXECUTE FUNCTION incident_activity_append_only();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_incident_activity_append_only ON incident_activity;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS incident_activity_append_only();");

            migrationBuilder.DropTable(
                name: "incident_activity");

            migrationBuilder.DropTable(
                name: "incident");
        }
    }
}
