using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace RcpSystem.Models;

public class ApplicationUser : IdentityUser
{
    [Required]
    [MaxLength(50)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string LastName { get; set; } = string.Empty;
    public ICollection<RfidCard> RfidCards { get; set; } = new List<RfidCard>();
    public ICollection<WorkLog> WorkLogs { get; set; } = new List<WorkLog>();
    public ICollection<ShiftAssignment> ShiftAssignments { get; set; } = new List<ShiftAssignment>();
}
