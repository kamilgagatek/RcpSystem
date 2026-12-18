using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RcpSystem.Data;
using RcpSystem.Models;

namespace RcpSystem.Controllers;

[Authorize(Roles = "Employer,Admin")]
public class EmployerController : Controller
{
    private readonly ApplicationDbContext _databaseContext;
    private readonly UserManager<ApplicationUser> _userManager;

    public EmployerController(
        ApplicationDbContext databaseContext,
        UserManager<ApplicationUser> userManager)
    {
        _databaseContext = databaseContext;
        _userManager = userManager;
    }

    public IActionResult Index()
    {
        return RedirectToAction(nameof(AttendanceReport));
    }

    public async Task<IActionResult> AttendanceReport()
    {
        List<DailyAttendanceReportRow> reportRows = await _databaseContext.Database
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
                ORDER BY WorkDate DESC, DepartmentName ASC, LastName ASC")
            .ToListAsync();

        // Osoby, których ostatnie dzisiejsze odbicie to wejście (IN)
        DateTime todayUtc = DateTime.UtcNow.Date;
        DateTime tomorrowUtc = todayUtc.AddDays(1);

        var todayScans = await _databaseContext.WorkLogs
            .AsNoTracking()
            .Include(log => log.User)
            .Where(log => log.ScanTime >= todayUtc && log.ScanTime < tomorrowUtc)
            .OrderByDescending(log => log.ScanTime)
            .ToListAsync();

        var departmentsToday = reportRows
            .Where(row => row.WorkDate.Date == todayUtc)
            .ToDictionary(row => row.UserId, row => row.DepartmentName);

        List<CurrentlyPresentRow> currentlyPresent = todayScans
            .GroupBy(log => log.UserId)
            .Select(group => group.First())
            .Where(lastLog => lastLog.Direction == "IN")
            .Select(lastLog => new CurrentlyPresentRow
            {
                FullName = lastLog.User != null
                    ? $"{lastLog.User.FirstName} {lastLog.User.LastName}"
                    : lastLog.UserId,
                DepartmentName = departmentsToday.GetValueOrDefault(lastLog.UserId, "Brak działu"),
                EnteredAt = lastLog.ScanTime
            })
            .OrderBy(person => person.FullName)
            .ToList();

        var departmentStats = reportRows
            .GroupBy(row => string.IsNullOrWhiteSpace(row.DepartmentName) ? "Brak działu" : row.DepartmentName)
            .Select(group => new
            {
                Department = group.Key,
                Minutes = group.Sum(row => row.WorkedMinutes ?? 0),
                Scans = group.Sum(row => row.ScansCount)
            })
            .OrderByDescending(item => item.Minutes)
            .ThenByDescending(item => item.Scans)
            .ToList();

        bool hasWorkedMinutes = departmentStats.Any(item => item.Minutes > 0);
        ViewBag.ChartLabels = departmentStats.Select(item => item.Department).ToList();
        ViewBag.ChartValues = departmentStats
            .Select(item => hasWorkedMinutes ? item.Minutes : item.Scans)
            .ToList();
        ViewBag.ChartUnit = hasWorkedMinutes ? "min" : "skanów";
        ViewBag.ChartTitle = hasWorkedMinutes
            ? "Czas pracy według działów"
            : "Odbicia według działów";

        ViewBag.TotalMinutes = reportRows.Sum(row => row.WorkedMinutes ?? 0);
        ViewBag.TotalScans = reportRows.Sum(row => row.ScansCount);
        ViewBag.CurrentlyPresent = currentlyPresent;

        return View(reportRows);
    }


    public async Task<IActionResult> Cards()
    {
        List<RfidCard> rfidCards = await _databaseContext.RfidCards
            .Include(rfidCard => rfidCard.User)
            .OrderByDescending(rfidCard => rfidCard.AssignedAt)
            .ToListAsync();

        ViewBag.UsersSelectList = await BuildUsersSelectListAsync();
        return View(rfidCards);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCard(string cardUid, string userId)
    {
        string cleanedCardUid = (cardUid ?? string.Empty).Trim().ToUpper();

        if (string.IsNullOrWhiteSpace(cleanedCardUid) || string.IsNullOrWhiteSpace(userId))
        {
            TempData["ErrorMessage"] = "Podaj numer UID karty oraz wybierz pracownika.";
            return RedirectToAction(nameof(Cards));
        }

        if (cleanedCardUid.Length > 32)
        {
            TempData["ErrorMessage"] = "Numer UID karty może mieć maksymalnie 32 znaki.";
            return RedirectToAction(nameof(Cards));
        }

        bool cardAlreadyExists = await _databaseContext.RfidCards
            .AnyAsync(rfidCard => rfidCard.CardUid == cleanedCardUid);

        if (cardAlreadyExists)
        {
            TempData["ErrorMessage"] = $"Karta {cleanedCardUid} jest już w systemie.";
            return RedirectToAction(nameof(Cards));
        }

        ApplicationUser? selectedUser = await _userManager.FindByIdAsync(userId);
        if (selectedUser == null)
        {
            TempData["ErrorMessage"] = "Nie znaleziono wybranego użytkownika.";
            return RedirectToAction(nameof(Cards));
        }

        RfidCard newCard = new RfidCard
        {
            CardUid = cleanedCardUid,
            UserId = selectedUser.Id,
            IsActive = true,
            AssignedAt = DateTime.UtcNow
        };

        _databaseContext.RfidCards.Add(newCard);
        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Dodano kartę {cleanedCardUid} dla {selectedUser.FirstName} {selectedUser.LastName}.";
        return RedirectToAction(nameof(Cards));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleCardStatus(int cardId)
    {
        RfidCard? rfidCard = await _databaseContext.RfidCards.FindAsync(cardId);
        if (rfidCard == null)
        {
            return NotFound();
        }

        rfidCard.IsActive = !rfidCard.IsActive;
        await _databaseContext.SaveChangesAsync();

        string statusText = rfidCard.IsActive ? "aktywowana" : "zablokowana";
        TempData["SuccessMessage"] = $"Karta {rfidCard.CardUid} została {statusText}.";
        return RedirectToAction(nameof(Cards));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCard(int cardId)
    {
        RfidCard? rfidCard = await _databaseContext.RfidCards.FindAsync(cardId);
        if (rfidCard == null)
        {
            return NotFound();
        }

        bool hasLinkedWorkLogs = await _databaseContext.WorkLogs
            .AnyAsync(workLog => workLog.RfidCardId == cardId);

        if (hasLinkedWorkLogs)
        {
            TempData["ErrorMessage"] = $"Nie można usunąć karty {rfidCard.CardUid}, bo ma już zapisane odbicia. Możesz ją zablokować.";
            return RedirectToAction(nameof(Cards));
        }

        _databaseContext.RfidCards.Remove(rfidCard);
        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Usunięto kartę {rfidCard.CardUid}.";
        return RedirectToAction(nameof(Cards));
    }

    public async Task<IActionResult> WorkLogs()
    {
        List<WorkLog> workLogs = await _databaseContext.WorkLogs
            .Include(workLog => workLog.User)
            .Include(workLog => workLog.RfidCard)
            .OrderByDescending(workLog => workLog.ScanTime)
            .ToListAsync();

        return View(workLogs);
    }

    public async Task<IActionResult> EditWorkLog(int id)
    {
        WorkLog? workLog = await _databaseContext.WorkLogs
            .Include(log => log.User)
            .Include(log => log.RfidCard)
            .FirstOrDefaultAsync(log => log.Id == id);

        if (workLog == null)
        {
            return NotFound();
        }

        return View(workLog);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditWorkLog(int id, DateTime scanTime, string direction)
    {
        WorkLog? workLog = await _databaseContext.WorkLogs.FindAsync(id);
        if (workLog == null)
        {
            return NotFound();
        }

        string cleanedDirection = (direction ?? string.Empty).Trim().ToUpper();
        if (cleanedDirection != "IN" && cleanedDirection != "OUT")
        {
            TempData["ErrorMessage"] = "Wybierz kierunek odbicia: IN lub OUT.";
            return RedirectToAction(nameof(EditWorkLog), new { id });
        }

        string changedBy = GetCurrentActorLabel();

        await using var transaction = await _databaseContext.Database.BeginTransactionAsync();
        await SetSessionAppUserAsync(changedBy);

        workLog.ScanTime = scanTime;
        workLog.Direction = cleanedDirection;
        await _databaseContext.SaveChangesAsync();

        await transaction.CommitAsync();

        TempData["SuccessMessage"] = $"Zapisano zmiany w odbiciu #{id}.";
        return RedirectToAction(nameof(WorkLogs));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteWorkLog(int id)
    {
        WorkLog? workLog = await _databaseContext.WorkLogs.FindAsync(id);
        if (workLog == null)
        {
            return NotFound();
        }

        string changedBy = GetCurrentActorLabel();

        await using var transaction = await _databaseContext.Database.BeginTransactionAsync();
        await SetSessionAppUserAsync(changedBy);

        _databaseContext.WorkLogs.Remove(workLog);
        await _databaseContext.SaveChangesAsync();

        await transaction.CommitAsync();

        TempData["SuccessMessage"] = $"Usunięto odbicie #{id}.";
        return RedirectToAction(nameof(WorkLogs));
    }

    public async Task<IActionResult> AuditLogs()
    {
        List<AuditLog> auditLogs = await _databaseContext.AuditLogs
            .OrderByDescending(auditLog => auditLog.ChangedAt)
            .ToListAsync();

        return View(auditLogs);
    }

    public async Task<IActionResult> Shifts()
    {
        List<Shift> shifts = await _databaseContext.Shifts
            .Include(shift => shift.ShiftAssignments)
                .ThenInclude(shiftAssignment => shiftAssignment.User)
            .OrderByDescending(shift => shift.Date)
            .ThenBy(shift => shift.DepartmentName)
            .ThenBy(shift => shift.StartTime)
            .ToListAsync();

        ViewBag.UsersSelectList = await BuildUsersSelectListAsync();
        return View(shifts);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateShift(
        DateOnly date,
        TimeSpan startTime,
        TimeSpan endTime,
        string departmentName)
    {
        string cleanedDepartment = (departmentName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanedDepartment))
        {
            TempData["ErrorMessage"] = "Podaj nazwę działu (np. Magazyn, Biuro).";
            return RedirectToAction(nameof(Shifts));
        }

        if (endTime == startTime)
        {
            TempData["ErrorMessage"] = "Godzina zakończenia musi być inna niż godzina rozpoczęcia.";
            return RedirectToAction(nameof(Shifts));
        }

        Shift newShift = new Shift
        {
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            DepartmentName = cleanedDepartment
        };

        _databaseContext.Shifts.Add(newShift);
        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Dodano wpis dla działu „{cleanedDepartment}” ({date:yyyy-MM-dd}).";
        return RedirectToAction(nameof(Shifts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteShift(int shiftId)
    {
        Shift? shift = await _databaseContext.Shifts.FindAsync(shiftId);
        if (shift == null)
        {
            return NotFound();
        }

        _databaseContext.Shifts.Remove(shift);
        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Usunięto wpis dla działu „{shift.DepartmentName}”.";
        return RedirectToAction(nameof(Shifts));
    }

        public async Task<IActionResult> EditShift(int id)
    {
        Shift? shift = await _databaseContext.Shifts.FindAsync(id);
        if (shift == null)
        {
            return NotFound();
        }

        return View(shift);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditShift(
        int id,
        DateOnly date,
        TimeSpan startTime,
        TimeSpan endTime,
        string departmentName)
    {
        Shift? shift = await _databaseContext.Shifts.FindAsync(id);
        if (shift == null)
        {
            return NotFound();
        }

        string cleanedDepartment = (departmentName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanedDepartment))
        {
            TempData["ErrorMessage"] = "Podaj nazwę działu.";
            return RedirectToAction(nameof(EditShift), new { id });
        }

        if (endTime == startTime)
        {
            TempData["ErrorMessage"] = "Godzina zakończenia musi być inna niż godzina rozpoczęcia.";
            return RedirectToAction(nameof(EditShift), new { id });
        }

        shift.Date = date;
        shift.StartTime = startTime;
        shift.EndTime = endTime;
        shift.DepartmentName = cleanedDepartment;

        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Zaktualizowano wpis dla działu „{cleanedDepartment}”.";
        return RedirectToAction(nameof(Shifts));
    }


    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignEmployeeToShift(int shiftId, string userId, string? note)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            TempData["ErrorMessage"] = "Wybierz pracownika.";
            return RedirectToAction(nameof(Shifts));
        }

        bool assignmentExists = await _databaseContext.ShiftAssignments
            .AnyAsync(assignment => assignment.ShiftId == shiftId && assignment.UserId == userId);

        if (assignmentExists)
        {
            TempData["ErrorMessage"] = "Ten pracownik jest już przypisany do tego działu w tym dniu.";
            return RedirectToAction(nameof(Shifts));
        }

        ShiftAssignment newAssignment = new ShiftAssignment
        {
            ShiftId = shiftId,
            UserId = userId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        };

        _databaseContext.ShiftAssignments.Add(newAssignment);
        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = "Przypisano pracownika.";
        return RedirectToAction(nameof(Shifts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveEmployeeFromShift(int shiftId, string userId)
    {
        ShiftAssignment? assignment = await _databaseContext.ShiftAssignments
            .FindAsync(userId, shiftId);

        if (assignment == null)
        {
            return NotFound();
        }

        _databaseContext.ShiftAssignments.Remove(assignment);
        await _databaseContext.SaveChangesAsync();

        TempData["SuccessMessage"] = "Wypisano pracownika.";
        return RedirectToAction(nameof(Shifts));
    }

    private string GetCurrentActorLabel()
    {
        string rawName = User.Identity?.Name ?? "Nieznany";
        return rawName.Length > 100 ? rawName[..100] : rawName;
    }

    private async Task SetSessionAppUserAsync(string appUser)
    {
        await _databaseContext.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @u NVARCHAR(100) = {appUser}; EXEC sp_set_session_context @key = N'AppUser', @value = @u;");
    }

    private async Task<List<SelectListItem>> BuildUsersSelectListAsync()
    {
        var users = await _userManager.Users
            .AsNoTracking()
            .OrderBy(user => user.LastName)
            .ThenBy(user => user.FirstName)
            .Select(user => new
            {
                user.Id,
                user.FirstName,
                user.LastName,
                user.Email
            })
            .ToListAsync();

        return users
            .Select(user => new SelectListItem
            {
                Value = user.Id,
                Text = $"{user.FirstName} {user.LastName} ({user.Email})"
            })
            .ToList();
    }
}
