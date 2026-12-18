using System.ComponentModel.DataAnnotations;

namespace RcpSystem.Models;

public class AuditLog
{
    public int Id { get; set; }

    public int WorkLogId { get; set; }

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(20)]
    public string ActionType { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? OldValue { get; set; }

    [MaxLength(100)]
    public string? NewValue { get; set; }

    [MaxLength(100)]
    public string? ChangedBy { get; set; }
}
