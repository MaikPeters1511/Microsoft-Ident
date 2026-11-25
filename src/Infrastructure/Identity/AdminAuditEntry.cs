namespace App.Infrastructure.Identity;

/// <summary>Nur anfügen. ActorId null: durch die Anwendung selbst (erster Administrator).</summary>
public sealed class AdminAuditEntry
{
    public long Id { get; set; }
    public string? ActorId { get; set; }
    public required string TargetId { get; set; }
    public required string Action { get; set; }
    public DateTimeOffset At { get; set; }
}
