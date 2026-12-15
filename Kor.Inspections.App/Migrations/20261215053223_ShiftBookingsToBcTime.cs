using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kor.Inspections.App.Migrations
{
    /// <summary>
    /// BC stayed on UTC-7 on 2026-11-01. Until then the app converted with "Pacific
    /// Standard Time", which is UTC-8 from 2026-11-01 09:00Z, so appointments from that
    /// instant are stored one hour late. This moves them back so each keeps the clock time
    /// the client chose. Apply it together with the build that uses "British Columbia
    /// Standard Time"; revert it (Down) together with a rollback of that build.
    /// </summary>
    public partial class ShiftBookingsToBcTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE dbo.Bookings
SET StartUtc = DATEADD(hour, -1, StartUtc),
    EndUtc = DATEADD(hour, -1, EndUtc)
WHERE StartUtc >= CONVERT(datetime2, '2026-11-01T09:00:00', 126);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE dbo.Bookings
SET StartUtc = DATEADD(hour, 1, StartUtc),
    EndUtc = DATEADD(hour, 1, EndUtc)
WHERE StartUtc >= CONVERT(datetime2, '2026-11-01T08:00:00', 126);");
        }
    }
}
