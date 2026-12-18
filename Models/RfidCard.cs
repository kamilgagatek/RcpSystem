using System.ComponentModel.DataAnnotations;

namespace RcpSystem.Models;

public class RfidCard
{
    public int Id { get; set; } 

    [Required]
    [MaxLength(32)]
    public string CardUid { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
}
