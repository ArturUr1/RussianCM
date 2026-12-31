using System;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations;

// CMU14: the two providers share the same primary key and cascade contract.
public abstract class DistressTelemetryMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var pg = ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";
        migrationBuilder.CreateTable(
            name: "rucm_distress_telemetry",
            columns: table => new
            {
                round_id = table.Column<int>(type: pg ? "integer" : "INTEGER", nullable: false),
                sequence = table.Column<int>(type: pg ? "integer" : "INTEGER", nullable: false),
                payload = table.Column<string>(type: pg ? "text" : "TEXT", nullable: false),
                recorded_at = table.Column<DateTime>(type: pg ? "timestamp with time zone" : "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_rucm_distress_telemetry", row => row.round_id);
                table.ForeignKey(
                    name: "FK_rucm_distress_telemetry_round_round_id",
                    column: row => row.round_id,
                    principalTable: "round",
                    principalColumn: "round_id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "rucm_distress_telemetry");
    }
}
