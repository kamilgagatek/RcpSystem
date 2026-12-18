using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RcpSystem.Data;
using RcpSystem.Models;

namespace RcpSystem.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private static readonly string[] AllowedRoles = new[] { "Employee", "Employer", "Admin" };

    private readonly ApplicationDbContext _databaseContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public AdminController(
        ApplicationDbContext databaseContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager)
    {
        _databaseContext = databaseContext;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public IActionResult Index()
    {
        return RedirectToAction(nameof(Users));
    }

    public async Task<IActionResult> Users()
    {
        List<ApplicationUser> users = await _userManager.Users
            .AsNoTracking()
            .OrderBy(user => user.LastName)
            .ThenBy(user => user.FirstName)
            .ToListAsync();

        Dictionary<string, int> cardCounts = await _databaseContext.RfidCards
            .GroupBy(card => card.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.UserId, item => item.Count);

        Dictionary<string, int> logCounts = await _databaseContext.WorkLogs
            .GroupBy(log => log.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.UserId, item => item.Count);

        List<UserListItemViewModel> result = new();
        foreach (ApplicationUser user in users)
        {
            IList<string> roles = await _userManager.GetRolesAsync(user);
            result.Add(new UserListItemViewModel
            {
                Id = user.Id,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email ?? string.Empty,
                Role = roles.FirstOrDefault() ?? "Employee",
                CardsCount = cardCounts.GetValueOrDefault(user.Id, 0),
                WorkLogsCount = logCounts.GetValueOrDefault(user.Id, 0)
            });
        }

        ViewBag.AvailableRoles = AllowedRoles;
        ViewBag.CurrentUserId = _userManager.GetUserId(User) ?? string.Empty;
        return View(result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateUser(
        string firstName,
        string lastName,
        string email,
        string password,
        string role)
    {
        string cleanedFirstName = (firstName ?? string.Empty).Trim();
        string cleanedLastName = (lastName ?? string.Empty).Trim();
        string cleanedEmail = (email ?? string.Empty).Trim();
        string selectedRole = AllowedRoles.Contains(role) ? role : "Employee";

        if (string.IsNullOrWhiteSpace(cleanedFirstName)
            || string.IsNullOrWhiteSpace(cleanedLastName)
            || string.IsNullOrWhiteSpace(cleanedEmail)
            || string.IsNullOrWhiteSpace(password))
        {
            TempData["ErrorMessage"] = "Uzupełnij imię, nazwisko, e-mail oraz hasło.";
            return RedirectToAction(nameof(Users));
        }

        if (await _userManager.FindByEmailAsync(cleanedEmail) != null)
        {
            TempData["ErrorMessage"] = $"Konto z adresem {cleanedEmail} już istnieje.";
            return RedirectToAction(nameof(Users));
        }

        if (!await _roleManager.RoleExistsAsync(selectedRole))
        {
            await _roleManager.CreateAsync(new IdentityRole(selectedRole));
        }

        ApplicationUser newUser = new ApplicationUser
        {
            UserName = cleanedEmail,
            Email = cleanedEmail,
            FirstName = cleanedFirstName,
            LastName = cleanedLastName,
            EmailConfirmed = true
        };

        IdentityResult createResult = await _userManager.CreateAsync(newUser, password);
        if (!createResult.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", createResult.Errors.Select(error => error.Description));
            return RedirectToAction(nameof(Users));
        }

        await _userManager.AddToRoleAsync(newUser, selectedRole);

        TempData["SuccessMessage"] = $"Dodano użytkownika {cleanedFirstName} {cleanedLastName}.";
        return RedirectToAction(nameof(Users));
    }

    public async Task<IActionResult> EditUser(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            return NotFound();
        }

        IList<string> roles = await _userManager.GetRolesAsync(user);
        ViewBag.CurrentRole = roles.FirstOrDefault() ?? "Employee";
        ViewBag.AvailableRoles = AllowedRoles;
        return View(user);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditUser(
        string id,
        string firstName,
        string lastName,
        string email,
        string role)
    {
        ApplicationUser? user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            return NotFound();
        }

        string cleanedFirstName = (firstName ?? string.Empty).Trim();
        string cleanedLastName = (lastName ?? string.Empty).Trim();
        string cleanedEmail = (email ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(cleanedFirstName)
            || string.IsNullOrWhiteSpace(cleanedLastName)
            || string.IsNullOrWhiteSpace(cleanedEmail))
        {
            TempData["ErrorMessage"] = "Imię, nazwisko i adres e-mail są wymagane.";
            return RedirectToAction(nameof(EditUser), new { id });
        }

        ApplicationUser? duplicate = await _userManager.FindByEmailAsync(cleanedEmail);
        if (duplicate != null && duplicate.Id != user.Id)
        {
            TempData["ErrorMessage"] = $"Adres {cleanedEmail} jest już zajęty.";
            return RedirectToAction(nameof(EditUser), new { id });
        }

        if (!AllowedRoles.Contains(role))
        {
            TempData["ErrorMessage"] = "Nieprawidłowa rola.";
            return RedirectToAction(nameof(EditUser), new { id });
        }

        if (user.Id == _userManager.GetUserId(User) && role != "Admin")
        {
            TempData["ErrorMessage"] = "Nie możesz odebrać sobie roli Administratora.";
            return RedirectToAction(nameof(EditUser), new { id });
        }

        user.FirstName = cleanedFirstName;
        user.LastName = cleanedLastName;

        IdentityResult updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", updateResult.Errors.Select(error => error.Description));
            return RedirectToAction(nameof(EditUser), new { id });
        }

        if (!string.Equals(user.Email, cleanedEmail, StringComparison.OrdinalIgnoreCase))
        {
            IdentityResult emailResult = await _userManager.SetEmailAsync(user, cleanedEmail);
            if (!emailResult.Succeeded)
            {
                TempData["ErrorMessage"] = string.Join(" ", emailResult.Errors.Select(error => error.Description));
                return RedirectToAction(nameof(EditUser), new { id });
            }

            IdentityResult userNameResult = await _userManager.SetUserNameAsync(user, cleanedEmail);
            if (!userNameResult.Succeeded)
            {
                TempData["ErrorMessage"] = string.Join(" ", userNameResult.Errors.Select(error => error.Description));
                return RedirectToAction(nameof(EditUser), new { id });
            }
        }

        IList<string> currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.FirstOrDefault() != role)
        {
            if (currentRoles.Any())
            {
                await _userManager.RemoveFromRolesAsync(user, currentRoles);
            }

            if (!await _roleManager.RoleExistsAsync(role))
            {
                await _roleManager.CreateAsync(new IdentityRole(role));
            }

            await _userManager.AddToRoleAsync(user, role);
        }

        TempData["SuccessMessage"] = $"Zaktualizowano konto {cleanedFirstName} {cleanedLastName}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string userId, string newRole)
    {
        if (!AllowedRoles.Contains(newRole))
        {
            TempData["ErrorMessage"] = "Nieprawidłowa rola.";
            return RedirectToAction(nameof(Users));
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return NotFound();
        }

        if (user.Id == _userManager.GetUserId(User) && newRole != "Admin")
        {
            TempData["ErrorMessage"] = "Nie możesz odebrać sobie roli Administratora.";
            return RedirectToAction(nameof(Users));
        }

        IList<string> currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Any())
        {
            await _userManager.RemoveFromRolesAsync(user, currentRoles);
        }

        if (!await _roleManager.RoleExistsAsync(newRole))
        {
            await _roleManager.CreateAsync(new IdentityRole(newRole));
        }

        await _userManager.AddToRoleAsync(user, newRole);

        TempData["SuccessMessage"] = $"Zmieniono rolę użytkownika {user.Email}.";
        return RedirectToAction(nameof(Users));
    }

    public async Task<IActionResult> ResetPassword(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            return NotFound();
        }

        return View(user);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string id, string newPassword, string confirmPassword)
    {
        ApplicationUser? user = await _userManager.FindByIdAsync(id);
        if (user == null)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword != confirmPassword)
        {
            TempData["ErrorMessage"] = "Hasła nie mogą być puste i muszą być identyczne.";
            return RedirectToAction(nameof(ResetPassword), new { id });
        }

        string resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        IdentityResult resetResult = await _userManager.ResetPasswordAsync(user, resetToken, newPassword);

        if (!resetResult.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", resetResult.Errors.Select(error => error.Description));
            return RedirectToAction(nameof(ResetPassword), new { id });
        }

        TempData["SuccessMessage"] = $"Zresetowano hasło dla konta {user.Email}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser(string userId)
    {
        ApplicationUser? user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return NotFound();
        }

        if (user.Id == _userManager.GetUserId(User))
        {
            TempData["ErrorMessage"] = "Nie możesz usunąć własnego konta.";
            return RedirectToAction(nameof(Users));
        }

        bool hasCards = await _databaseContext.RfidCards.AnyAsync(card => card.UserId == userId);
        bool hasLogs = await _databaseContext.WorkLogs.AnyAsync(log => log.UserId == userId);
        bool hasAssignments = await _databaseContext.ShiftAssignments.AnyAsync(assignment => assignment.UserId == userId);

        if (hasCards || hasLogs)
        {
            TempData["ErrorMessage"] = "Nie można usunąć użytkownika, który ma przypisane karty lub odbicia w historii.";
            return RedirectToAction(nameof(Users));
        }

        if (hasAssignments)
        {
            TempData["ErrorMessage"] = "Nie można usunąć użytkownika, który jest przypisany do grafiku. Usuń najpierw jego przypisania w zakładce Działy.";
            return RedirectToAction(nameof(Users));
        }

        IdentityResult deleteResult = await _userManager.DeleteAsync(user);
        if (!deleteResult.Succeeded)
        {
            TempData["ErrorMessage"] = "Nie udało się usunąć użytkownika.";
            return RedirectToAction(nameof(Users));
        }

        TempData["SuccessMessage"] = $"Usunięto konto {user.Email}.";
        return RedirectToAction(nameof(Users));
    }
}
