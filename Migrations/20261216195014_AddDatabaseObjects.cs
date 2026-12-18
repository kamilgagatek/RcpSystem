using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RcpSystem.Migrations
{
    public partial class AddDatabaseObjects : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.Sql(@"
                CREATE OR ALTER PROCEDURE dbo.sp_RegisterCardScan
                    @CardUid NVARCHAR(32)
                AS
                BEGIN
                    SET NOCOUNT ON;

                    DECLARE @FoundCardId INT;
                    DECLARE @FoundUserId NVARCHAR(450);
                    DECLARE @IsCardActive BIT;
                    DECLARE @LastDirection NVARCHAR(10);
                    DECLARE @NextDirection NVARCHAR(10);

                    -- Szukamy karty w bazie po numerze UID
                    SELECT
                        @FoundCardId = dbo.RfidCards.Id,
                        @FoundUserId = dbo.RfidCards.UserId,
                        @IsCardActive = dbo.RfidCards.IsActive
                    FROM dbo.RfidCards
                    WHERE dbo.RfidCards.CardUid = @CardUid;

                    -- Jeśli karta nie istnieje albo jest zablokowana -> odmowa
                    IF @FoundCardId IS NULL OR @IsCardActive = 0
                    BEGIN
                        SELECT
                            'DENIED' AS Status,
                            'NONE' AS Direction,
                            N'Nieznana lub nieaktywna karta' AS Message;
                        RETURN;
                    END

                    -- Sprawdzamy ostatnie odbicie tego pracownika, żeby ustalić czy teraz wchodzi czy wychodzi
                    SELECT TOP 1
                        @LastDirection = dbo.WorkLogs.Direction
                    FROM dbo.WorkLogs
                    WHERE dbo.WorkLogs.UserId = @FoundUserId
                    ORDER BY dbo.WorkLogs.ScanTime DESC, dbo.WorkLogs.Id DESC;

                    IF @LastDirection = 'IN'
                    BEGIN
                        SET @NextDirection = 'OUT';
                    END
                    ELSE
                    BEGIN
                        SET @NextDirection = 'IN';
                    END

                    -- Zapisujemy nowe odbicie w tabeli WorkLogs
                    INSERT INTO dbo.WorkLogs (ScanTime, Direction, UserId, RfidCardId)
                    VALUES (GETUTCDATE(), @NextDirection, @FoundUserId, @FoundCardId);

                    -- Zwracamy komunikat powitalny/pożegnalny dla czytnika
                    SELECT
                        'GRANTED' AS Status,
                        @NextDirection AS Direction,
                        dbo.Users.FirstName + N' ' + dbo.Users.LastName AS Message
                    FROM dbo.Users
                    WHERE dbo.Users.Id = @FoundUserId;
                END
            ");

            migrationBuilder.Sql(@"
                CREATE OR ALTER TRIGGER dbo.trg_WorkLogs_Audit
                ON dbo.WorkLogs
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;

                    -- Przypadek 1: Edycja istniejącego rekordu (dane są jednocześnie w 'deleted' i 'inserted')
                    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        INSERT INTO dbo.AuditLogs (WorkLogId, ChangedAt, ActionType, OldValue, NewValue)
                        SELECT
                            deleted.Id,
                            GETUTCDATE(),
                            'UPDATE',
                            deleted.Direction + N' (' + CAST(deleted.ScanTime AS NVARCHAR(30)) + N')',
                            inserted.Direction + N' (' + CAST(inserted.ScanTime AS NVARCHAR(30)) + N')'
                        FROM deleted
                        INNER JOIN inserted ON deleted.Id = inserted.Id;
                    END
                    -- Przypadek 2: Usunięcie rekordu (dane są tylko w tablicy 'deleted')
                    ELSE IF EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        INSERT INTO dbo.AuditLogs (WorkLogId, ChangedAt, ActionType, OldValue, NewValue)
                        SELECT
                            deleted.Id,
                            GETUTCDATE(),
                            'DELETE',
                            deleted.Direction + N' (' + CAST(deleted.ScanTime AS NVARCHAR(30)) + N')',
                            NULL
                        FROM deleted;
                    END
                END
            ");
            
            migrationBuilder.Sql(@"
                CREATE OR ALTER FUNCTION dbo.fn_CalculateWorkedMinutes
                (
                    @UserId NVARCHAR(450),
                    @WorkDate DATE
                )
                RETURNS INT
                AS
                BEGIN
                    DECLARE @TotalMinutes INT = 0;
                    DECLARE @CurrentScanTime DATETIME2;
                    DECLARE @CurrentDirection NVARCHAR(10);
                    DECLARE @EntryTime DATETIME2 = NULL;

                    -- Kursor przechodzi chronologicznie przez wszystkie odbicia pracownika z danego dnia
                    DECLARE ScanCursor CURSOR LOCAL FAST_FORWARD FOR
                        SELECT
                            dbo.WorkLogs.ScanTime,
                            dbo.WorkLogs.Direction
                        FROM dbo.WorkLogs
                        WHERE dbo.WorkLogs.UserId = @UserId
                          AND CAST(dbo.WorkLogs.ScanTime AS DATE) = @WorkDate
                        ORDER BY dbo.WorkLogs.ScanTime ASC, dbo.WorkLogs.Id ASC;

                    OPEN ScanCursor;
                    FETCH NEXT FROM ScanCursor INTO @CurrentScanTime, @CurrentDirection;

                    WHILE @@FETCH_STATUS = 0
                    BEGIN
                        IF @CurrentDirection = 'IN'
                        BEGIN
                            -- Zapamiętujemy godzinę wejścia
                            SET @EntryTime = @CurrentScanTime;
                        END
                        ELSE IF @CurrentDirection = 'OUT' AND @EntryTime IS NOT NULL
                        BEGIN
                            -- Parujemy wyjście z wcześniejszym wejściem i doliczamy różnicę minut
                            SET @TotalMinutes = @TotalMinutes + DATEDIFF(MINUTE, @EntryTime, @CurrentScanTime);
                            SET @EntryTime = NULL;
                        END

                        FETCH NEXT FROM ScanCursor INTO @CurrentScanTime, @CurrentDirection;
                    END

                    CLOSE ScanCursor;
                    DEALLOCATE ScanCursor;

                    RETURN @TotalMinutes;
                END
            ");

            migrationBuilder.Sql(@"
                CREATE OR ALTER VIEW dbo.vw_DailyAttendanceReport
                AS
                SELECT
                    dbo.Users.Id AS UserId,
                    dbo.Users.FirstName,
                    dbo.Users.LastName,
                    dbo.Users.Email,
                    CAST(dbo.WorkLogs.ScanTime AS DATE) AS WorkDate,
                    MIN(dbo.WorkLogs.ScanTime) AS FirstIn,
                    MAX(dbo.WorkLogs.ScanTime) AS LastOut,
                    COUNT(dbo.WorkLogs.Id) AS ScansCount,
                    dbo.fn_CalculateWorkedMinutes(dbo.Users.Id, CAST(dbo.WorkLogs.ScanTime AS DATE)) AS WorkedMinutes
                FROM dbo.Users
                INNER JOIN dbo.WorkLogs ON dbo.Users.Id = dbo.WorkLogs.UserId
                GROUP BY
                    dbo.Users.Id,
                    dbo.Users.FirstName,
                    dbo.Users.LastName,
                    dbo.Users.Email,
                    CAST(dbo.WorkLogs.ScanTime AS DATE);
            ");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS dbo.vw_DailyAttendanceReport;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS dbo.fn_CalculateWorkedMinutes;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS dbo.trg_WorkLogs_Audit;");
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.sp_RegisterCardScan;");
        }
    }
}
