using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Sqlite;

// CMU14 migration
[DbContext(typeof(SqliteServerDbContext))]
[Migration("20261230125500_RuMCDistressTelemetry")]
public sealed class RuMCDistressTelemetry : DistressTelemetryMigration;
