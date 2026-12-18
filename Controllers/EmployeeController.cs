using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RcpSystem.Data;
using RcpSystem.Models;

namespace RcpSystem.Controllers;

[Authorize(Roles = "Employee")]
public class EmployeeController : Controller
{
    private readonly ApplicationDbContext _databaseContext;
    private readonly UserManager<ApplicationUser> _userManager;

    public EmployeeController(
        ApplicationDbContext databaseContext,
        UserManager<ApplicationUser> userManager)
    {
        _databaseContext = databaseContext;
        _userManager = userManager;
    }

    public IActionResult Index()
    {
        return RedirectToAction(nameof(MyWorkLogs));
    }

    public async Task<IActionResult> MyWorkLogs()
    {
        string? currentUserId = _userManager.GetUserId(User);
        if (string.IsNullOrEmpty(currentUserId))
        {
            return Challenge();
        }

        List<WorkLog> myWorkLogs = await _databaseContext.WorkLogs
            .Include(workLog => workLog.RfidCard)
            .Where(workLog => workLog.UserId == currentUserId)
            .OrderByDescending(workLog => workLog.ScanTime)
            .ToListAsync();

        List<DailyAttendanceReportRow> myDailyReport = await _databaseContext.Database
            .SqlQueryRaw<DailyAttendanceReportRow>(@"
                SELECT
                    UserId,
                    FirstName,
                    LastName,
                    DepartmentName,
                    WorkDate,
                    FirstIn,
                    LastOut,
                    ScansCount,
                    WorkedMinutes
                FROM dbo.vw_DailyAttendanceReport
                WHERE UserId = {0}
                ORDER BY WorkDate DESC", currentUserId)
            .ToListAsync();

        ViewBag.MyAttendanceReport = myDailyReport;
        return View(myWorkLogs);
    }

    public async Task<IActionResult> MyShifts()
    {
        string? currentUserId = _userManager.GetUserId(User);
        if (string.IsNullOrEmpty(currentUserId))
        {
            return Challenge();
        }

        List<ShiftAssignment> myAssignments = await _databaseContext.ShiftAssignments
            .Include(shiftAssignment => shiftAssignment.Shift)
            .Where(shiftAssignment => shiftAssignment.UserId == currentUserId)
            .OrderByDescending(shiftAssignment => shiftAssignment.Shift!.Date)
            .ThenBy(shiftAssignment => shiftAssignment.Shift!.StartTime)
            .ToListAsync();

        return View(myAssignments);
    }
}
