using System.ComponentModel.DataAnnotations;

namespace RcpSystem.Models;

public class ShiftAssignment
{
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }

    [MaxLength(200)]
    public string? Note { get; set; }
}
