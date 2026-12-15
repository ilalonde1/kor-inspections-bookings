# KOR Inspections Bookings - HANDOVER

## STATE NOW - 14 Dec 2026 22:44 BCDT (`date`), written by the Inspections Bookings lead. Read first.

- **What it is:** the public field-review booking site, `bookings.korstructural.com`. ASP.NET Core 8 Razor Pages
  (`Kor.Inspections.App`), xUnit tests in `Kor.Inspections.Tests`, Playwright e2e under
  `Kor.Inspections.App/tests/e2e`. Deploy with `scripts/deploy-bookings.ps1`.
- **Live:** B59 (code `3364ecb`), deployed 14 Dec 22:35; 102 of 102 files matched. Backup on KOR-APP01:
  `C:\inetpub\_backup\bookings-20261214-223553`. B58 was an earlier package of the same work, never deployed.
- **Clock (row 1243):** the app uses "British Columbia Standard Time" (UTC-7 all winter). Migration
  `20261215053223_ShiftBookingsToBcTime` moved the 329 bookings from 1 Nov on back one hour in UTC, so their clock
  times did not change. **Rolling back to B57 or older also needs
  `dotnet ef database update DropRedundantBookingIndexes`**, or every booking since 1 Nov shows an hour early.
- **Deploys with a migration:** the deploy script does not apply migrations. Run `dotnet ef database update` from
  `Kor.Inspections.App` (it targets the live database).
- **Assign drop-down (Griffin):** `InspectionRules:FirstInspectorEmails` in `appsettings.json` lists who comes first
  (Ken Rodgers, Tyler Viesulas); everyone else is A-Z.
- **Tests:** 152 passed on 14 Dec. The classes using `SqlServerFixture` (LocalDB) were not run: office rule #115289.
- **On develop, not live:** `84d4d2c` keeps test files and development settings out of the package; it goes with the next build.
- **Browser tests:** they cannot run now: their sign-in account (e2e-admin) was disabled 19 Nov. How to run them is in `tests/e2e/README.md`.
- **Open:** board rows 10265 (deploy script to C#) and 10266 (live site writes no log). Two old git stashes are Ian's to keep or drop.
  Teams meeting for "(Virtual)" inspectors, waiting on an Azure AD grant only Ian can make. Client text
  still says "2:00 p.m. Pacific" (Index, Manage, confirmation email); Ian to say if it should read "BC time".

## Five questions to answer before any work
1. **Where do things stand?** The STATE NOW block above, the board rows for this repo, `git status` / `git log`.
2. **What is next, in order?** The open board rows, owner "Inspections Bookings". Anything else is Ian's to decide.
3. **Three traps:**
   - `Kor.Inspections.App/appsettings.json` and `appsettings.Production.json` are git-tracked with real secrets
     (Graph and AzureAd client secrets, SQL password, Deltek DSN). Never echo them, never "clean them up"
     unasked; rotation is Ian's call.
   - Booking times are stored in UTC and converted with `InspectionRules:TimeZoneId`. Changing that zone moves
     every stored booking on screen unless a migration moves the stored times with it.
   - SQL Server here is case-insensitive collation: a `col <> LOWER(col)` check returns 0 rows whatever the data.
     Force `COLLATE Latin1_General_BIN`.
4. **Who owns what?** This repo's lead: the code, tests, handover, board rows, pushes of reviewed commits, and
   deploys Ian has asked for. The Framework lead: the framework (start routine, guards, handover shape). Codex:
   bounded tasks from a lead only. Ian: the yes for a deploy, Azure AD, secret rotation.
5. **What must you not touch?** The live site without Ian's yes, and after hours only. `.claude/settings.local.json`
   and the tracked appsettings secrets are not yours to change unasked. Work goes on `develop`, merged to `main`;
   no feature branches. Publish the csproj, not the folder, or the test project lands in the build.
