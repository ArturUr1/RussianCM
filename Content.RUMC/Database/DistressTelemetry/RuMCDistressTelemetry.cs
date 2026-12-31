using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Content.Server.Database;

// CMU14: one complete snapshot per Distress Signal round.
[Table("rucm_distress_telemetry")]
public sealed class RuMCDistressTelemetry
{
    [Key, ForeignKey(nameof(Round))]
    public int RoundId { get; set; }
    public Round Round { get; set; } = default!;
    public int Sequence { get; set; }
    public required string Payload { get; set; }
    public DateTime RecordedAt { get; set; }
}
