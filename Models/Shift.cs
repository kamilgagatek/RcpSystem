using System.ComponentModel.DataAnnotations;

namespace RcpSystem.Models;

public class Shift
{
    public int Id { get; set; }

    public DateOnly Date { get; set; }

    public TimeSpan StartTime { get; set; }

    public TimeSpan EndTime { get; set; }

    [Required]
    [MaxLength(50)]
    public string DepartmentName { get; set; } = string.Empty;

    public ICollection<ShiftAssignment> ShiftAssignments { get; set; } = new List<ShiftAssignment>();
}
