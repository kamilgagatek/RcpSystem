using System.ComponentModel.DataAnnotations;

namespace RcpSystem.Models;

public class WorkLog
{
    public int Id { get; set; }

    public DateTime ScanTime { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(10)]
    public string Direction { get; set; } = string.Empty; 

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public int RfidCardId { get; set; }
    public RfidCard? RfidCard { get; set; }
}
