using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RcpSystem.Data;

namespace RcpSystem.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/scan")]
public class ScanApiController : ControllerBase
{
    private readonly ApplicationDbContext _databaseContext;
    private readonly ILogger<ScanApiController> _logger;

    public ScanApiController(
        ApplicationDbContext databaseContext,
        ILogger<ScanApiController> logger)
    {
        _databaseContext = databaseContext;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> RegisterScan([FromBody] CardScanRequest? request)
    {
        string cleanedCardUid = (request?.CardUid ?? string.Empty).Trim().ToUpper();

        if (string.IsNullOrWhiteSpace(cleanedCardUid))
        {
            return BadRequest(new
            {
                status = "DENIED",
                direction = "NONE",
                message = "Brak numeru UID karty."
            });
        }

        if (cleanedCardUid.Length > 32)
        {
            return BadRequest(new
            {
                status = "DENIED",
                direction = "NONE",
                message = "Numer UID karty może mieć maksymalnie 32 znaki."
            });
        }

        try
        {
            SqlParameter cardUidParameter = new("@CardUid", SqlDbType.NVarChar, 32)
            {
                Value = cleanedCardUid
            };

            // Używamy ToListAsync() zamiast FirstOrDefaultAsync(), żeby EF Core
            // nie owijał wywołania EXEC w podzapytanie (SQL Server tego nie wspiera).
            List<ScanProcedureResult> procedureRows = await _databaseContext.Database
                .SqlQueryRaw<ScanProcedureResult>(
                    "EXEC dbo.sp_RegisterCardScan @CardUid",
                    cardUidParameter)
                .ToListAsync();

            ScanProcedureResult? procedureResult = procedureRows.FirstOrDefault();

            string status = (procedureResult?.Status ?? "DENIED").Trim().ToUpper();
            string direction = (procedureResult?.Direction ?? "NONE").Trim().ToUpper();
            string message = (procedureResult?.Message ?? "Brak odpowiedzi procedury.").Trim();

            string employeeName = string.Empty;
            string displayFirstName = string.Empty;
            string displayLastName = string.Empty;

            if (status == "GRANTED")
            {
                employeeName = message;

                // Osobno pobieramy imię i nazwisko, żeby bezpiecznie rozdzielić je pod mały ekran OLED
                var cardOwner = await _databaseContext.RfidCards
                    .AsNoTracking()
                    .Where(card => card.CardUid == cleanedCardUid)
                    .Select(card => new
                    {
                        FirstName = card.User != null ? card.User.FirstName : string.Empty,
                        LastName = card.User != null ? card.User.LastName : string.Empty
                    })
                    .FirstOrDefaultAsync();

                if (cardOwner != null)
                {
                    string firstName = (cardOwner.FirstName ?? string.Empty).Trim();
                    string lastName = (cardOwner.LastName ?? string.Empty).Trim();

                    employeeName = $"{firstName} {lastName}".Trim();
                    displayFirstName = RemovePolishDiacritics(firstName);
                    displayLastName = RemovePolishDiacritics(lastName);
                }

                _logger.LogInformation(
                    "Skan zaakceptowany: UID={CardUid}, Kierunek={Direction}, Pracownik={EmployeeName}",
                    cleanedCardUid,
                    direction,
                    employeeName);
            }
            else
            {
                _logger.LogWarning(
                    "Skan odrzucony: UID={CardUid}, Status={Status}, Powód={Message}",
                    cleanedCardUid,
                    status,
                    message);
            }

            return Ok(new
            {
                status,
                direction,
                message,
                employeeName,
                displayFirstName,
                displayLastName
            });
        }
        catch (SqlException sqlException)
        {
            _logger.LogError(
                sqlException,
                "Błąd SQL podczas rejestracji skanu dla karty {CardUid}.",
                cleanedCardUid);

            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                status = "ERROR",
                direction = "NONE",
                message = "Błąd bazy danych podczas rejestracji skanu."
            });
        }
    }

    private static string RemovePolishDiacritics(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        return input
            .Replace('ą', 'a').Replace('Ą', 'A')
            .Replace('ć', 'c').Replace('Ć', 'C')
            .Replace('ę', 'e').Replace('Ę', 'E')
            .Replace('ł', 'l').Replace('Ł', 'L')
            .Replace('ń', 'n').Replace('Ń', 'N')
            .Replace('ó', 'o').Replace('Ó', 'O')
            .Replace('ś', 's').Replace('Ś', 'S')
            .Replace('ź', 'z').Replace('Ź', 'Z')
            .Replace('ż', 'z').Replace('Ż', 'Z');
    }
}

public sealed class CardScanRequest
{
    public string CardUid { get; set; } = string.Empty;
}

public sealed class ScanProcedureResult
{
    public string Status { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
