# RCP System

Aplikacja internetowa do rejestracji czasu pracy (RCP) zbudowana w **ASP.NET Core MVC (C#, .NET 10)** z wykorzystaniem **Entity Framework Core**, **Microsoft SQL Server** oraz **ASP.NET Identity**, zintegrowana z fizycznym czytnikiem kart RFID opartym na mikrokontrolerze **ESP32** (MFRC522 + OLED SSD1306).

## Główne funkcje
- **Role i kontrola dostępu (ASP.NET Identity):** Administrator (`Admin`), Pracodawca (`Employer`) oraz Pracownik (`Employee`).
- **Rejestracja odbić (`POST /api/scan`):** obsługa czytnika ESP32 z automatycznym wyznaczaniem kierunku (`IN`/`OUT`) przez procedurę `dbo.sp_RegisterCardScan`.
- **Karty RFID:** przypisywanie, aktywowanie i blokowanie kart (z ochroną przed usunięciem karty posiadającej historię odbić).
- **Audyt zmian:** korekta i usuwanie odbić z automatycznym zapisem historii w `AuditLogs` przez trigger `dbo.trg_WorkLogs_Audit` (`SESSION_CONTEXT` / `SYSTEM_USER`).
- **Działy, grafik i raporty:** planowanie zmian (`Users` i `Shifts` przez `ShiftAssignments`) oraz raport dzienny oparty na widoku `dbo.vw_DailyAttendanceReport`, funkcji `dbo.fn_CalculateWorkedMinutes` i procedurze `dbo.sp_GetAttendanceReport`.
- **Testy:** projekt testowy xUnit (EF Core InMemory) w katalogu `rcpSystem.Tests/`.

## Wymagania
- .NET 10 SDK
- Microsoft SQL Server (lokalna instancja lub kontener Docker)
- Klient SQL (np. DBeaver, SSMS)
- *(Opcjonalnie)* ESP32 z czytnikiem MFRC522 i wyświetlaczem OLED SSD1306

## Uruchomienie lokalne
1. W pliku `appsettings.json` uzupełnij hasło do SQL Servera w `ConnectionStrings:DefaultConnection` (docelowa baza: `RcpSystemDb`).
2. Przywróć pakiety i utwórz strukturę tabel:
   ```bash
   dotnet restore
   dotnet ef database update
   ```
3. Uruchom jednorazowo skrypt `database/objects.sql` na bazie `RcpSystemDb` (funkcja, widok, trigger, procedury).
4. Wystartuj aplikację:
   ```bash
   dotnet run --urls "http://0.0.0.0:5050"
   ```
5. *(Opcjonalnie)* Uruchom testy jednostkowe:
   ```bash
   dotnet test rcpSystem.Tests/RcpSystem.Tests.csproj
   ```
6. *(Opcjonalnie)* Przetestuj API skanu bez fizycznego czytnika:
   ```bash
   curl -X POST http://localhost:5050/api/scan \
     -H "Content-Type: application/json" \
     -d '{"cardUid":"77781165"}'
   ```
7. *(Opcjonalnie)* W szkicu w folderze `esp32/` uzupełnij `wifiNetworkName`, `wifiPassword` oraz `serverApiUrl` (`http://<IP_KOMPUTERA>:5050/api/scan`).

## Dane startowe (`Data/DbSeeder.cs`)
- **Administrator:** `admin@rcp.pl` / `Admin123!`
- **Pracodawca:** `szef@rcp.pl` / `Szef123!`
- **Pracownik:** `jan.kowalski@rcp.pl` / `Jan123!`
- **Karty startowe:** `77781165` (aktywna), `33B83638` (zablokowana)

## Dokumentacja
Pełny opis systemu, diagram ERD, instrukcja uruchomienia, zrzuty ekranu aplikacji oraz schemat połączeń czytnika RFID (ESP32) znajdują się w pliku `Dokumentacja.docx`.
