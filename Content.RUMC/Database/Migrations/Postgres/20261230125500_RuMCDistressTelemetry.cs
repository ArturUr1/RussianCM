using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

// CMU14 migration
[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261230125500_RuMCDistressTelemetry")]
public sealed class RuMCDistressTelemetry : DistressTelemetryMigration;
