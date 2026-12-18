using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RcpSystem.Models;

namespace RcpSystem.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        ApplicationDbContext databaseContext = serviceProvider
            .GetRequiredService<ApplicationDbContext>();
        RoleManager<IdentityRole> roleManager = serviceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();
        UserManager<ApplicationUser> userManager = serviceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        string[] roleNames = ["Admin", "Employer", "Employee"];
        foreach (string roleName in roleNames)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }

        await EnsureUserAsync(
            userManager,
            email: "admin@rcp.pl",
            password: "Admin123!",
            firstName: "Adam",
            lastName: "Administrator",
            roleName: "Admin");

        await EnsureUserAsync(
            userManager,
            email: "szef@rcp.pl",
            password: "Szef123!",
            firstName: "Anna",
            lastName: "Nowak",
            roleName: "Employer");

        ApplicationUser? employeeUser = await EnsureUserAsync(
            userManager,
            email: "jan.kowalski@rcp.pl",
            password: "Jan123!",
            firstName: "Jan",
            lastName: "Kowalski",
            roleName: "Employee");

        if (employeeUser != null)
        {
            await EnsureCardAsync(databaseContext, "77781165", employeeUser.Id, isActive: true);
            await EnsureCardAsync(databaseContext, "33B83638", employeeUser.Id, isActive: false);
        }

        if (!await databaseContext.Shifts.AnyAsync())
        {
            DateOnly today = DateOnly.FromDateTime(DateTime.Today);

            Shift warehouseShift = new Shift
            {
                DepartmentName = "Magazyn",
                Date = today,
                StartTime = new TimeSpan(8, 0, 0),
                EndTime = new TimeSpan(16, 0, 0)
            };

            Shift officeShift = new Shift
            {
                DepartmentName = "Biuro",
                Date = today,
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(17, 0, 0)
            };

            databaseContext.Shifts.AddRange(warehouseShift, officeShift);
            await databaseContext.SaveChangesAsync();

            if (employeeUser != null)
            {
                databaseContext.ShiftAssignments.Add(new ShiftAssignment
                {
                    ShiftId = warehouseShift.Id,
                    UserId = employeeUser.Id,
                    Note = "Stanowisko główne"
                });

                await databaseContext.SaveChangesAsync();
            }
        }
    }

    private static async Task<ApplicationUser?> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        string firstName,
        string lastName,
        string roleName)
    {
        ApplicationUser? existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser != null)
        {
            IList<string> existingRoles = await userManager.GetRolesAsync(existingUser);
            if (!existingRoles.Any())
            {
                await userManager.AddToRoleAsync(existingUser, roleName);
            }

            return existingUser;
        }

        ApplicationUser newUser = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = firstName,
            LastName = lastName,
            EmailConfirmed = true
        };

        IdentityResult createResult = await userManager.CreateAsync(newUser, password);
        if (!createResult.Succeeded)
        {
            string errors = string.Join("; ", createResult.Errors.Select(error => error.Description));
            throw new InvalidOperationException($"Nie udało się utworzyć konta {email}: {errors}");
        }

        await userManager.AddToRoleAsync(newUser, roleName);
        return newUser;
    }

    private static async Task EnsureCardAsync(
        ApplicationDbContext databaseContext,
        string cardUid,
        string userId,
        bool isActive)
    {
        bool exists = await databaseContext.RfidCards
            .AnyAsync(card => card.CardUid == cardUid);

        if (exists)
        {
            return;
        }

        databaseContext.RfidCards.Add(new RfidCard
        {
            CardUid = cardUid,
            UserId = userId,
            IsActive = isActive,
            AssignedAt = DateTime.UtcNow
        });

        await databaseContext.SaveChangesAsync();
    }
}
