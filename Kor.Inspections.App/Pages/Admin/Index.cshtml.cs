using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Kor.Inspections.App.Data;
using Kor.Inspections.App.Data.Models;
using Kor.Inspections.App.Options;
using Kor.Inspections.App.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kor.Inspections.App.Pages.Admin
{
    public class IndexModel : PageModel
    {
        private const int MaxQueryDays = 90;
        private const int PageSize = 50;

        private readonly InspectionsContext _db;
        private readonly TimeRuleService _timeRules;
        private readonly BookingService _bookingService;
        private readonly DeltekProjectService _deltekProjectService;
        private readonly ILogger<IndexModel> _logger;
        private readonly IReadOnlyList<string> _firstInspectorEmails;

        public IndexModel(
            InspectionsContext db,
            TimeRuleService timeRules,
            BookingService bookingService,
            DeltekProjectService deltekProjectService,
            ILogger<IndexModel> logger,
            IOptions<InspectionRulesOptions>? rules = null)
        {
            _firstInspectorEmails = rules?.Value.FirstInspectorEmails ?? new List<string>();
            _db = db;
            _timeRules = timeRules;
            _bookingService = bookingService;
            _deltekProjectService = deltekProjectService;
            _logger = logger;
        }

        public IList<BookingRow> Bookings { get; private set; } = new List<BookingRow>();

        public IList<Inspector> Inspectors { get; private set; } = new List<Inspector>();
        public List<string> AvailableManualTimes { get; private set; } = new();

        public IList<DayQuickAccessItem> DayQuickAccess { get; private set; } = new List<DayQuickAccessItem>();

        public DateOnly NextWorkdayDate { get; private set; }

        public sealed class DayQuickAccessItem
        {
            public DateOnly Date { get; init; }
            public string Label { get; init; } = string.Empty;
            public int Count { get; init; }
            public bool IsSelected { get; init; }
        }

        [TempData]
        public string? StatusMessage { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? Sort { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? Dir { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? View { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? Project { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? Inspector { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? DateFrom { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? DateTo { get; set; }

        [BindProperty(SupportsGet = true)]
        public int PageIndex { get; set; }

        public int TotalCount { get; private set; }

        [BindProperty]
        public ManualBookingInput ManualBooking { get; set; } = new();

        // --------------------------------------------------
        // VIEW MODEL
        // --------------------------------------------------

        public class BookingRow
        {
            public Guid BookingId { get; set; }

            public DateTime StartLocal { get; set; }
            public DateTime EndLocal { get; set; }

            // Used for Anytime AM/PM pill rendering in the booking row.
            public string? TimePreference { get; set; }

            public string ProjectNumber { get; set; } = string.Empty;
            public string ProjectAddress { get; set; } = string.Empty;
            public string? ProjectNumberDisplay { get; set; }
            public string? ProjectName { get; set; }

            public string ContactName { get; set; } = string.Empty;
            public string ContactPhone { get; set; } = string.Empty;
            public string ContactEmail { get; set; } = string.Empty;

            public string Status { get; set; } = string.Empty;
            public string? AssignedToValue { get; set; }
            public string AssignedTo { get; set; } = string.Empty;

            public string? Comments { get; set; }
        }

        public sealed class ManualBookingInput
        {
            [Required(ErrorMessage = "Kor Job Number is required.")]
            [RegularExpression(@"^\s*\d{5}-\d{2}.*$", ErrorMessage = "Job number must include a sub-number (e.g., 30844-01).")]
            [Display(Name = "Kor Job Number")]
            public string ProjectNumber { get; set; } = string.Empty;

            [Required(ErrorMessage = "Project address is required.")]
            [StringLength(255)]
            [Display(Name = "Project Address")]
            public string ProjectAddress { get; set; } = string.Empty;

            [Required(ErrorMessage = "Site contact name is required.")]
            [StringLength(80)]
            [Display(Name = "Site Contact Name")]
            public string ContactName { get; set; } = string.Empty;

            [Required(ErrorMessage = "Site contact phone is required.")]
            [RegularExpression(
                @"^\s*(\+?1[\s\-\.]?)?(\(?\d{3}\)?[\s\-\.]?)\d{3}[\s\-\.]?\d{4}\s*$",
                ErrorMessage = "Enter a valid 10-digit phone number.")]
            [StringLength(16)]
            [Display(Name = "Site Contact Phone")]
            public string ContactPhone { get; set; } = string.Empty;

            [Required(ErrorMessage = "Contact email is required.")]
            [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
            [StringLength(120)]
            [Display(Name = "Contact Email")]
            public string ContactEmail { get; set; } = string.Empty;

            [Required(ErrorMessage = "Inspection details are required.")]
            [StringLength(500, MinimumLength = 5, ErrorMessage = "Please provide a bit more detail (at least 5 characters).")]
            [Display(Name = "Inspection Details")]
            public string? Comments { get; set; }

            [Required(ErrorMessage = "Requested date is required.")]
            [Display(Name = "Requested Date")]
            public DateTime? RequestedDate { get; set; }

            [Required(ErrorMessage = "Requested time is required.")]
            [RegularExpression(@"^(AM|PM|\d{2}:\d{2})$", ErrorMessage = "Requested time must be AM, PM, or HH:mm.")]
            [Display(Name = "Requested Time")]
            public string RequestedTime { get; set; } = string.Empty;

            [Display(Name = "Override the 2:00 p.m. next-day cutoff")]
            public bool OverrideCutoff { get; set; }
        }

        // --------------------------------------------------

        public async Task OnGetAsync()
        {
            ViewData["Title"] = "Admin";
            InitializeManualBookingDefaults();
            await LoadDataAsync();
            await LoadManualBookingTimesAsync();
        }

        public string FormatPhone(string phone) => PhoneNormalizer.Format(phone);

        public IActionResult OnGetMobileActionLog(string evt)
        {
            if (string.IsNullOrWhiteSpace(evt))
                return new JsonResult(new { ok = false });

            if (evt != "mobile_call_clicked" &&
                evt != "mobile_map_clicked" &&
                evt != "mobile_route_clicked" &&
                evt != "desktop_call_clicked" &&
                evt != "desktop_map_clicked" &&
                evt != "desktop_route_clicked")
            {
                return new JsonResult(new { ok = false });
            }

            _logger.LogInformation(
                "AdminAction {Event} User={User}",
                evt,
                User?.Identity?.Name ?? "anonymous");

            return new JsonResult(new { ok = true });
        }

        public async Task<JsonResult> OnGetJobContactsAsync(string? projectNumber)
        {
            var base5 = ProjectNumberHelper.Base5((projectNumber ?? string.Empty).Trim());
            if (string.IsNullOrWhiteSpace(base5))
                return new JsonResult(Array.Empty<object>());

            var bookings = await _db.Bookings
                .AsNoTracking()
                .Where(b => b.ProjectNumber == base5 && b.ContactEmail != null)
                .OrderByDescending(b => b.CreatedUtc)
                .ToListAsync();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var contacts = new List<object>();
            foreach (var b in bookings)
            {
                var email = (b.ContactEmail ?? string.Empty).Trim();
                if (email.Length == 0 || !seen.Add(email))
                    continue;

                contacts.Add(new
                {
                    name = b.ContactName ?? string.Empty,
                    phone = PhoneNormalizer.Format(b.ContactPhone),
                    email,
                    address = b.ProjectAddress ?? string.Empty
                });
            }

            return new JsonResult(contacts);
        }

        public async Task<IActionResult> OnPostCreateAsync()
        {
            ViewData["Title"] = "Admin";

            if (!ValidateManualBookingInput())
            {
                await LoadDataAsync();
                return Page();
            }

            var requestedDate = DateOnly.FromDateTime(ManualBooking.RequestedDate!.Value);
            var (_, maxDate) = _timeRules.GetAllowedDateRangeUtcNow();
            var minDate = GetMinimumManualBookingDate(ManualBooking.OverrideCutoff, requestedDate);

            if (requestedDate < minDate || requestedDate > maxDate)
            {
                ModelState.AddModelError(
                    "ManualBooking.RequestedDate",
                    ManualBooking.OverrideCutoff
                        ? "Selected date is outside the allowed booking window, even with the cutoff override."
                        : "Selected date is outside the allowed booking window.");
                await LoadDataAsync();
                await LoadManualBookingTimesAsync();
                return Page();
            }

            var existingForDate = await _timeRules.GetExistingBookingsForLocalDateAsync(_db, requestedDate);
            var projectNumber = ProjectNumberHelper.Base5(ManualBooking.ProjectNumber.Trim());
            var submittedProjectNumberDisplay = ManualBooking.ProjectNumber.Trim();
            string? resolvedProjectName = null;
            try
            {
                var deltekProject = await _deltekProjectService
                    .GetProjectByNumberAsync(submittedProjectNumberDisplay, HttpContext.RequestAborted);
                resolvedProjectName = string.IsNullOrWhiteSpace(deltekProject?.ProjectName)
                    ? null
                    : deltekProject.ProjectName.Trim();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Deltek lookup failed for project name on admin manual create ({ProjectNumber}). Continuing without name.",
                    submittedProjectNumberDisplay);
            }
            var submittedContactEmail = ManualBooking.ContactEmail.Trim().ToLowerInvariant();
            DateTime startUtc;
            DateTime endUtc;

            if (ManualBooking.RequestedTime == "AM" || ManualBooking.RequestedTime == "PM")
            {
                var anchorTime = ManualBooking.RequestedTime == "AM"
                    ? new TimeOnly(8, 0)
                    : new TimeOnly(12, 0);

                startUtc = _timeRules.ConvertLocalToUtc(requestedDate, anchorTime);
                endUtc = startUtc.AddHours(4);
            }
            else
            {
                if (!TimeOnly.TryParseExact(ManualBooking.RequestedTime, "HH:mm", out var requestedTime))
                {
                    ModelState.AddModelError("ManualBooking.RequestedTime", "Invalid time selected.");
                    await LoadDataAsync();
                    await LoadManualBookingTimesAsync();
                    return Page();
                }

                var availableSlots = _timeRules.GetAvailableSlotsForDate(requestedDate, existingForDate, minDateOverride: minDate, allowNonBusinessDays: true).ToList();

                if (!availableSlots.Contains(requestedTime))
                {
                    ModelState.AddModelError(
                        "ManualBooking.RequestedTime",
                        "Selected time is no longer available. Please choose another time.");
                    await LoadDataAsync();
                    await LoadManualBookingTimesAsync();
                    return Page();
                }

                startUtc = _timeRules.ConvertLocalToUtc(requestedDate, requestedTime);
                endUtc = startUtc.AddMinutes(_timeRules.DefaultDurationMinutes);
            }
            var duplicateCutoffUtc = DateTime.UtcNow.AddMinutes(-2);

            var duplicateExists = await _db.Bookings
                .AsNoTracking()
                .AnyAsync(b =>
                    b.ProjectNumber == projectNumber &&
                    b.ContactEmail == submittedContactEmail &&
                    b.StartUtc == startUtc &&
                    b.Status != BookingStatus.Cancelled &&
                    b.CreatedUtc >= duplicateCutoffUtc);

            if (duplicateExists)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "This booking was already submitted recently. Please check the booking list before trying again.");
                await LoadDataAsync();
                await LoadManualBookingTimesAsync();
                return Page();
            }

            try
            {
                await _bookingService.CreateBookingAsync(
                    projectNumber,
                    ManualBooking.ProjectAddress.Trim(),
                    ManualBooking.ContactName.Trim(),
                    PhoneNormalizer.Normalize(ManualBooking.ContactPhone),
                    submittedContactEmail,
                    string.IsNullOrWhiteSpace(ManualBooking.Comments) ? null : ManualBooking.Comments.Trim(),
                    startUtc,
                    endUtc,
                    ManualBooking.RequestedTime is "AM" or "PM" ? ManualBooking.RequestedTime : null,
                    submittedProjectNumberDisplay,
                    resolvedProjectName);
            }
            catch (BookingSlotUnavailableException ex)
            {
                ModelState.AddModelError("ManualBooking.RequestedTime", ex.Message);
                await LoadDataAsync();
                await LoadManualBookingTimesAsync();
                return Page();
            }

            _logger.LogInformation(
                "Admin manual booking created: ProjectNumber={ProjectNumber} StartUtc={StartUtc} By={AdminUser} OverrideCutoff={OverrideCutoff}",
                projectNumber,
                startUtc,
                User.Identity?.Name,
                ManualBooking.OverrideCutoff);

            StatusMessage = ManualBooking.OverrideCutoff
                ? "Booking created with cutoff override."
                : "Booking created.";

            return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
        }

        public async Task<IActionResult> OnPostRefreshManualTimesAsync()
        {
            ViewData["Title"] = "Admin";
            InitializeManualBookingDefaults();
            await LoadDataAsync();
            await LoadManualBookingTimesAsync();
            return Page();
        }

        // --------------------------------------------------
        // ASSIGN
        // --------------------------------------------------

        private sealed class AssignResult
        {
            public bool Ok { get; init; }
            public string Message { get; init; } = string.Empty;
            public string? AssignedToValue { get; init; }
            public string AssignedDisplay { get; init; } = string.Empty;
            public string? Status { get; init; }
        }

        private async Task<AssignResult> ApplyAssignAsync(Guid id, string? assignedTo)
        {
            var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.BookingId == id);
            if (booking == null)
                return new AssignResult { Ok = false, Message = "Booking not found." };

            if (string.Equals(booking.Status, BookingStatus.Cancelled, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(booking.Status, BookingStatus.Completed, StringComparison.OrdinalIgnoreCase))
                return new AssignResult { Ok = false, Message = "Booking cannot be modified." };

            var oldAssignedTo = booking.AssignedTo;
            Inspector? inspector = null;

            if (!string.IsNullOrWhiteSpace(assignedTo) &&
                !assignedTo.Equals(BookingStatus.Unassigned, StringComparison.OrdinalIgnoreCase))
            {
                var assignedToTrimmed = assignedTo.Trim();
                inspector = await _db.Inspectors
                    .FirstOrDefaultAsync(i => i.Enabled && i.Email == assignedToTrimmed);

                if (inspector == null)
                    return new AssignResult { Ok = false, Message = $"Inspector '{assignedTo}' not found or is disabled." };
            }

            string assignedDisplay;
            string message;
            if (inspector == null)
            {
                booking.AssignedTo = null;
                booking.Status = BookingStatus.Unassigned;
                assignedDisplay = BookingStatus.Unassigned;
                message = "Booking marked unassigned.";
            }
            else
            {
                booking.AssignedTo = inspector.Email;
                assignedDisplay = inspector.DisplayName;
                if (booking.Status.Equals(BookingStatus.Unassigned, StringComparison.OrdinalIgnoreCase))
                    booking.Status = BookingStatus.Assigned;
                message = $"Booking assigned to {assignedDisplay}.";
            }

            var isUnassign = booking.AssignedTo is null;
            _db.BookingActions.Add(new BookingAction
            {
                BookingId = booking.BookingId,
                ActionType = isUnassign ? BookingActionType.Unassigned : BookingActionType.Assigned,
                PerformedBy = User.Identity?.Name,
                Notes = isUnassign
                    ? $"Unassigned (was: {oldAssignedTo ?? "none"})"
                    : $"Assigned to {assignedDisplay}",
                ActionUtc = DateTime.UtcNow
            });

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                return new AssignResult { Ok = false, Message = "This booking was just modified by another user. Please refresh and try again." };
            }

            _logger.LogInformation(
                "Admin booking assignment: BookingId={BookingId} AssignedTo={AssignedTo} By={AdminUser}",
                booking.BookingId, assignedDisplay, User.Identity?.Name);

            // Notify on any AssignedTo change to a new non-null inspector — covers both
            // the initial Unassigned -> Assigned transition and reassignments A -> B.
            var assignedToChanged = !string.Equals(
                oldAssignedTo ?? string.Empty,
                booking.AssignedTo ?? string.Empty,
                StringComparison.OrdinalIgnoreCase);

            if (assignedToChanged && !string.IsNullOrWhiteSpace(booking.AssignedTo))
            {
                await _bookingService.SendAssignmentEmailAsync(
                    booking,
                    isReassignment: !string.IsNullOrWhiteSpace(oldAssignedTo));
            }

            return new AssignResult
            {
                Ok = true,
                Message = message,
                AssignedToValue = booking.AssignedTo,
                AssignedDisplay = assignedDisplay,
                Status = booking.Status
            };
        }

        public async Task<IActionResult> OnPostAssignAsync(Guid id, string assignedTo)
        {
            var result = await ApplyAssignAsync(id, assignedTo);
            StatusMessage = result.Message;
            return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
        }

        public async Task<IActionResult> OnPostAssignAjaxAsync(Guid id, string assignedTo)
        {
            var result = await ApplyAssignAsync(id, assignedTo);
            return new JsonResult(new
            {
                ok = result.Ok,
                message = result.Message,
                bookingId = id,
                assignedToValue = result.AssignedToValue,
                assignedTo = result.AssignedDisplay,
                status = result.Status
            });
        }
        // --------------------------------------------------
        // CANCEL
        // --------------------------------------------------

        public async Task<IActionResult> OnPostCancelAsync(Guid id)
        {
            var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.BookingId == id);

            if (booking == null)
            {
                StatusMessage = "Booking not found.";
                return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
            }

            if (string.Equals(booking.Status, BookingStatus.Cancelled, StringComparison.OrdinalIgnoreCase))
            {
                StatusMessage = "Booking cancelled.";
                return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
            }

            // Completed bookings are immutable here, matching Assign and Edit.
            if (string.Equals(booking.Status, BookingStatus.Completed, StringComparison.OrdinalIgnoreCase))
            {
                StatusMessage = "Booking cannot be modified.";
                return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
            }

            booking.Status = BookingStatus.Cancelled;
            _db.BookingActions.Add(new BookingAction
            {
                BookingId = booking.BookingId,
                ActionType = BookingActionType.Cancelled,
                PerformedBy = User.Identity?.Name,
                ActionUtc = DateTime.UtcNow
            });
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                StatusMessage = "This booking was just modified by another user. Please refresh and try again.";
                return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
            }

            _logger.LogInformation(
                "Admin booking cancellation: BookingId={BookingId} By={AdminUser}",
                booking.BookingId,
                User.Identity?.Name);

            await _bookingService.SendCancellationEmailsAsync(booking);

            StatusMessage = "Booking cancelled.";
            return RedirectToPage(new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex });
        }

        // --------------------------------------------------
        // EDIT — reschedule and/or change inspection details
        // --------------------------------------------------

        public sealed class EditBookingInput
        {
            [Required(ErrorMessage = "Requested date is required.")]
            public DateTime? RequestedDate { get; set; }

            [Required(ErrorMessage = "Requested time is required.")]
            [RegularExpression(@"^(AM|PM|\d{2}:\d{2})$", ErrorMessage = "Requested time must be AM, PM, or HH:mm.")]
            public string RequestedTime { get; set; } = string.Empty;

            public bool OverrideCutoff { get; set; }

            // Null when the form didn't post the field (leave details unchanged).
            public string? Comments { get; set; }
        }

        /// <summary>
        /// Available HH:mm slots for the given date, excluding the booking being
        /// edited. Used by the inline Edit panel so its time dropdown reflects
        /// the booking's own date instead of the manual-create panel's date.
        /// </summary>
        public async Task<JsonResult> OnGetEditTimesAsync(Guid id, string? date, bool overrideCutoff)
        {
            if (!DateTime.TryParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsedDate))
            {
                return new JsonResult(Array.Empty<string>());
            }

            var requestedDate = DateOnly.FromDateTime(parsedDate);
            var minDate = GetMinimumManualBookingDate(overrideCutoff, requestedDate);
            var existingForDate = await _timeRules.GetExistingBookingsForLocalDateAsync(_db, requestedDate);
            var existingExcludingSelf = existingForDate.Where(b => b.BookingId != id).ToList();

            var slots = _timeRules
                .GetAvailableSlotsForDate(requestedDate, existingExcludingSelf, minDateOverride: minDate, allowNonBusinessDays: true)
                .Select(t => t.ToString("HH:mm"))
                .ToList();

            return new JsonResult(slots);
        }

        public async Task<IActionResult> OnPostEditAsync(Guid id, [FromForm] EditBookingInput edit)
        {
            var redirectArgs = new { sort = Sort, dir = Dir, view = View, project = Project, inspector = Inspector, dateFrom = DateFrom, dateTo = DateTo, pageIndex = PageIndex };

            var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.BookingId == id);
            if (booking == null)
            {
                StatusMessage = "Booking not found.";
                return RedirectToPage(redirectArgs);
            }

            if (string.Equals(booking.Status, BookingStatus.Cancelled, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(booking.Status, BookingStatus.Completed, StringComparison.OrdinalIgnoreCase))
            {
                StatusMessage = "Booking cannot be modified.";
                return RedirectToPage(redirectArgs);
            }

            if (!edit.RequestedDate.HasValue ||
                string.IsNullOrWhiteSpace(edit.RequestedTime))
            {
                StatusMessage = "Requested date and time are required.";
                return RedirectToPage(redirectArgs);
            }

            var requestedDate = DateOnly.FromDateTime(edit.RequestedDate.Value);

            DateTime newStartUtc;
            DateTime newEndUtc;
            string? newTimePreference = null;
            TimeOnly? requestedTime = null;

            if (edit.RequestedTime == "AM" || edit.RequestedTime == "PM")
            {
                newTimePreference = edit.RequestedTime;
                var anchorTime = edit.RequestedTime == "AM"
                    ? new TimeOnly(8, 0)
                    : new TimeOnly(12, 0);

                newStartUtc = _timeRules.ConvertLocalToUtc(requestedDate, anchorTime);
                newEndUtc = newStartUtc.AddHours(4);
            }
            else
            {
                if (!TimeOnly.TryParseExact(edit.RequestedTime, "HH:mm", out var parsedTime))
                {
                    StatusMessage = "Invalid time selected.";
                    return RedirectToPage(redirectArgs);
                }

                requestedTime = parsedTime;
                newStartUtc = _timeRules.ConvertLocalToUtc(requestedDate, parsedTime);
                newEndUtc = newStartUtc.AddMinutes(_timeRules.DefaultDurationMinutes);
            }

            var oldStartUtc = booking.StartUtc;
            var oldEndUtc = booking.EndUtc;
            var oldTimePreference = booking.TimePreference;
            var oldComments = booking.Comments;

            var scheduleChanged =
                newStartUtc != oldStartUtc ||
                newEndUtc != oldEndUtc ||
                !string.Equals(newTimePreference, oldTimePreference, StringComparison.Ordinal);

            var newComments = oldComments;
            if (edit.Comments is not null)
            {
                var trimmed = edit.Comments.Trim();
                newComments = trimmed.Length == 0 ? null : trimmed;
            }
            var commentsChanged = !string.Equals(newComments ?? string.Empty, oldComments ?? string.Empty, StringComparison.Ordinal);

            if (!scheduleChanged && !commentsChanged)
            {
                StatusMessage = "No changes made.";
                return RedirectToPage(redirectArgs);
            }

            // Same rules as admin manual create (ManualBookingInput.Comments).
            if (commentsChanged && (newComments is null || newComments.Length < 5 || newComments.Length > 500))
            {
                StatusMessage = "Inspection details must be between 5 and 500 characters.";
                return RedirectToPage(redirectArgs);
            }

            // Date/time rules only apply when the schedule changes, so details can
            // still be corrected on a booking that is already inside the cutoff.
            if (scheduleChanged)
            {
                var (_, maxDate) = _timeRules.GetAllowedDateRangeUtcNow();
                var minDate = GetMinimumManualBookingDate(edit.OverrideCutoff, requestedDate);

                if (requestedDate < minDate || requestedDate > maxDate)
                {
                    StatusMessage = edit.OverrideCutoff
                        ? "Selected date is outside the allowed booking window, even with the cutoff override."
                        : "Selected date is outside the allowed booking window.";
                    return RedirectToPage(redirectArgs);
                }

                if (requestedTime is { } slotTime)
                {
                    // Slot availability — EXCLUDE the booking being edited so it doesn't conflict with itself.
                    var existingForDate = await _timeRules.GetExistingBookingsForLocalDateAsync(_db, requestedDate);
                    var existingExcludingSelf = existingForDate.Where(b => b.BookingId != id).ToList();
                    var availableSlots = _timeRules.GetAvailableSlotsForDate(requestedDate, existingExcludingSelf, minDateOverride: minDate, allowNonBusinessDays: true).ToList();

                    if (!availableSlots.Contains(slotTime))
                    {
                        StatusMessage = "Selected time is no longer available. Please choose another time.";
                        return RedirectToPage(redirectArgs);
                    }
                }

                // Authoritative overlap check (exclude self). Protects AM/PM branches that
                // otherwise wouldn't catch a slot that's already at capacity, and tightens
                // the HH:mm race window between the upstream availableSlots check and save.
                var slotAvailable = await _bookingService.IsSlotAvailableAsync(
                    newStartUtc,
                    newEndUtc,
                    excludeBookingId: id,
                    ct: HttpContext.RequestAborted);
                if (!slotAvailable)
                {
                    StatusMessage = "Selected time is no longer available. Please choose another time.";
                    return RedirectToPage(redirectArgs);
                }
            }

            string? unassignedInspector = null;

            if (scheduleChanged)
            {
                booking.StartUtc = newStartUtc;
                booking.EndUtc = newEndUtc;
                booking.TimePreference = newTimePreference;

                // If the local date changed, the saved RouteOrder is meaningless on the new day.
                var tz = _timeRules.TimeZone;
                var oldDateLocal = TimeZoneInfo.ConvertTimeFromUtc(oldStartUtc, tz).Date;
                var newDateLocal = TimeZoneInfo.ConvertTimeFromUtc(newStartUtc, tz).Date;
                if (oldDateLocal != newDateLocal)
                    booking.RouteOrder = null;

                _db.BookingActions.Add(new BookingAction
                {
                    BookingId = booking.BookingId,
                    ActionType = BookingActionType.Edited,
                    PerformedBy = User.Identity?.Name,
                    Notes = $"From {oldStartUtc:yyyy-MM-dd HH:mm}Z to {newStartUtc:yyyy-MM-dd HH:mm}Z",
                    ActionUtc = DateTime.UtcNow
                });

                // A rescheduled inspection goes back to the unassigned pool so the
                // office re-plans it; the previous inspector is emailed that they're off it.
                if (!string.IsNullOrWhiteSpace(booking.AssignedTo))
                {
                    unassignedInspector = booking.AssignedTo;
                    booking.AssignedTo = null;
                    booking.Status = BookingStatus.Unassigned;
                    booking.RouteOrder = null;

                    _db.BookingActions.Add(new BookingAction
                    {
                        BookingId = booking.BookingId,
                        ActionType = BookingActionType.Unassigned,
                        PerformedBy = User.Identity?.Name,
                        Notes = $"Unassigned due to reschedule (was: {unassignedInspector})",
                        ActionUtc = DateTime.UtcNow
                    });
                }
            }

            if (commentsChanged)
            {
                booking.Comments = newComments;

                _db.BookingActions.Add(new BookingAction
                {
                    BookingId = booking.BookingId,
                    ActionType = BookingActionType.Edited,
                    PerformedBy = User.Identity?.Name,
                    Notes = $"Details changed. Previous: {oldComments ?? "(none)"}",
                    ActionUtc = DateTime.UtcNow
                });
            }

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _db.ChangeTracker.Clear();
                StatusMessage = "This booking was just modified by another user. Please refresh and try again.";
                return RedirectToPage(redirectArgs);
            }
            catch (DbUpdateException ex) when (
                DbUpdateExceptionClassifier.IsNamedUniqueConstraintViolation(
                    ex,
                    "IX_Bookings_NoDuplicateActiveSlot"))
            {
                _db.ChangeTracker.Clear();
                StatusMessage = "Cannot reschedule: another active booking already exists for this contact at the selected time.";
                return RedirectToPage(redirectArgs);
            }

            _logger.LogInformation(
                "Admin booking edit: BookingId={BookingId} OldStartUtc={OldStartUtc} NewStartUtc={NewStartUtc} DetailsChanged={DetailsChanged} UnassignedInspector={UnassignedInspector} By={AdminUser} OverrideCutoff={OverrideCutoff}",
                booking.BookingId,
                oldStartUtc,
                newStartUtc,
                commentsChanged,
                unassignedInspector,
                User.Identity?.Name,
                edit.OverrideCutoff);

            // Details-only changes send no email.
            if (scheduleChanged)
                await _bookingService.SendRescheduledEmailsAsync(booking, oldStartUtc, oldEndUtc, oldTimePreference, unassignedInspector);

            StatusMessage = (scheduleChanged, unassignedInspector is not null, commentsChanged) switch
            {
                (true, true, _) => "Booking rescheduled and set to Unassigned — please assign an inspector.",
                (true, false, true) => "Booking rescheduled and details updated.",
                (true, false, false) => "Booking rescheduled.",
                _ => "Booking details updated."
            };
            return RedirectToPage(redirectArgs);
        }

        // --------------------------------------------------
        // LOAD GRID
        // --------------------------------------------------

        private async Task LoadDataAsync()
        {
            var tz = _timeRules.TimeZone;

            Inspectors = InspectorOrdering.ForAssignment(
                await _db.Inspectors.Where(i => i.Enabled).ToListAsync(),
                _firstInspectorEmails);

            var inspectorsByEmail = Inspectors
                .Where(i => !string.IsNullOrWhiteSpace(i.Email))
                .ToDictionary(i => i.Email, i => i.DisplayName, StringComparer.OrdinalIgnoreCase);

            var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
            var defaultDate = nowLocal.Date.AddDays(1);
            while (!_timeRules.IsBusinessDay(DateOnly.FromDateTime(defaultDate)))
                defaultDate = defaultDate.AddDays(1);
            NextWorkdayDate = DateOnly.FromDateTime(defaultDate);
            var windowStartLocal = defaultDate;
            var windowEndLocal = defaultDate.AddDays(1);

            if (DateTime.TryParseExact(DateFrom, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var dateFromLocal))
            {
                windowStartLocal = dateFromLocal.Date;
            }
            else
            {
                DateFrom = defaultDate.ToString("yyyy-MM-dd");
            }

            if (DateTime.TryParseExact(DateTo, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var dateToLocal))
            {
                windowEndLocal = dateToLocal.Date.AddDays(1);
            }
            else
            {
                DateTo = defaultDate.ToString("yyyy-MM-dd");
            }

            if ((windowEndLocal - windowStartLocal).TotalDays > MaxQueryDays)
            {
                windowEndLocal = windowStartLocal.AddDays(MaxQueryDays);
                DateTo = windowEndLocal.AddDays(-1).ToString("yyyy-MM-dd");
            }

            var startUtc = TimeZoneInfo.ConvertTimeToUtc(windowStartLocal, tz);
            var endUtc = TimeZoneInfo.ConvertTimeToUtc(windowEndLocal, tz);

            var query = _db.Bookings
                .Where(b =>
                    b.StartUtc >= startUtc &&
                    b.StartUtc < endUtc);

            if (!string.Equals(View, "all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(b => b.Status != BookingStatus.Completed && b.Status != BookingStatus.Cancelled);
            }

            if (!string.IsNullOrWhiteSpace(Project))
            {
                var projectFilter = Project.Trim();
                query = query.Where(b => b.ProjectNumber.Contains(projectFilter));
            }

            if (!string.IsNullOrWhiteSpace(Inspector))
            {
                var inspectorFilter = Inspector.Trim();
                var matchingInspectors = Inspectors
                    .Where(i =>
                        i.DisplayName.Contains(inspectorFilter, StringComparison.OrdinalIgnoreCase) ||
                        i.Email.Contains(inspectorFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var matchingInspectorEmails = matchingInspectors
                    .Select(i => i.Email)
                    .ToList();

                var matchingInspectorNames = matchingInspectors
                    .Select(i => i.DisplayName)
                    .ToList();

                query = query.Where(b =>
                    (b.AssignedTo ?? "").Contains(inspectorFilter) ||
                    matchingInspectorEmails.Contains(b.AssignedTo ?? "") ||
                    matchingInspectorNames.Contains(b.AssignedTo ?? ""));
            }

            query = (Sort?.ToLower(), Dir?.ToLower()) switch
            {
                ("job", "desc") => query.OrderByDescending(b => b.ProjectNumber),
                ("job", _) => query.OrderBy(b => b.ProjectNumber),

                ("status", "desc") => query.OrderByDescending(b => b.Status),
                ("status", _) => query.OrderBy(b => b.Status),

                ("assigned", "desc") => query.OrderByDescending(b => b.AssignedTo),
                ("assigned", _) => query.OrderBy(b => b.AssignedTo),

                ("date", "desc") => query.OrderByDescending(b => b.StartUtc),
                _ => query.OrderBy(b => b.StartUtc),
            };

            TotalCount = await query.CountAsync();

            if (PageIndex < 0)
                PageIndex = 0;

            var rawBookings = await query
                .Skip(PageIndex * PageSize)
                .Take(PageSize)
                .ToListAsync();

            Bookings = rawBookings.Select(b =>
            {
                var startLocal = TimeZoneInfo.ConvertTimeFromUtc(b.StartUtc, tz);
                var endLocal = TimeZoneInfo.ConvertTimeFromUtc(b.EndUtc, tz);

                return new BookingRow
                {
                    BookingId = b.BookingId,
                    StartLocal = startLocal,
                    EndLocal = endLocal,

                    TimePreference = string.IsNullOrWhiteSpace(b.TimePreference)
                        ? null
                        : b.TimePreference.ToUpper(),

                    ProjectNumber = b.ProjectNumber,
                    ProjectAddress = b.ProjectAddress ?? "",
                    ProjectNumberDisplay = b.ProjectNumberDisplay,
                    ProjectName = b.ProjectName,
                    ContactName = b.ContactName,
                    ContactPhone = b.ContactPhone,
                    ContactEmail = b.ContactEmail ?? "",
                    Status = b.Status,
                    AssignedToValue = b.AssignedTo,
                    AssignedTo = BookingDisplayHelper.ResolveAssignedToDisplay(b.AssignedTo, inspectorsByEmail) ?? BookingStatus.Unassigned,
                    Comments = b.Comments
                };
            }).ToList();

            await LoadDayQuickAccessAsync(tz, nowLocal);
        }

        private async Task LoadDayQuickAccessAsync(TimeZoneInfo tz, DateTime nowLocal)
        {
            const int DayQuickAccessCount = 6;

            var todayLocal = DateOnly.FromDateTime(nowLocal.Date);
            var businessDays = new List<DateOnly>(DayQuickAccessCount);
            var cursor = todayLocal;
            while (businessDays.Count < DayQuickAccessCount)
            {
                if (_timeRules.IsBusinessDay(cursor))
                    businessDays.Add(cursor);
                cursor = cursor.AddDays(1);
            }

            var rangeStart = todayLocal;
            var rangeEnd = businessDays[^1];
            var rangeStartUtc = TimeZoneInfo.ConvertTimeToUtc(
                rangeStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), tz);
            var rangeEndUtc = TimeZoneInfo.ConvertTimeToUtc(
                rangeEnd.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), tz);

            var startsUtc = await _db.Bookings
                .AsNoTracking()
                .Where(b =>
                    b.StartUtc >= rangeStartUtc &&
                    b.StartUtc < rangeEndUtc &&
                    b.Status != BookingStatus.Cancelled &&
                    b.Status != BookingStatus.Completed)
                .Select(b => b.StartUtc)
                .ToListAsync();

            var countsByDate = startsUtc
                .GroupBy(s => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(s, tz)))
                .ToDictionary(g => g.Key, g => g.Count());

            // Weekends/holidays only get a button when an (admin-booked) inspection falls on them.
            var days = new List<DateOnly>();
            for (var d = rangeStart; d <= rangeEnd; d = d.AddDays(1))
            {
                if (_timeRules.IsBusinessDay(d) || countsByDate.GetValueOrDefault(d, 0) > 0)
                {
                    days.Add(d);
                }
            }

            DateOnly? selectedDate = null;
            if (string.Equals(DateFrom, DateTo, StringComparison.Ordinal) &&
                DateOnly.TryParseExact(DateFrom, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,
                    out var parsedSelected))
            {
                selectedDate = parsedSelected;
            }

            DayQuickAccess = days.Select(d => new DayQuickAccessItem
            {
                Date = d,
                Label = BuildDayQuickLabel(d, todayLocal),
                Count = countsByDate.GetValueOrDefault(d, 0),
                IsSelected = selectedDate == d
            }).ToList();
        }

        private static string BuildDayQuickLabel(DateOnly date, DateOnly today)
        {
            if (date == today) return $"Today ({date:MMM d})";
            if (date == today.AddDays(1)) return $"Tomorrow ({date:MMM d})";
            return $"{date:dddd} {date:MMM d}";
        }

        // --------------------------------------------------

        public string ToggleDir(string column)
        {
            if (Sort?.Equals(column, StringComparison.OrdinalIgnoreCase) == true
                && Dir == "asc")
                return "desc";

            return "asc";
        }

        private void InitializeManualBookingDefaults()
        {
            if (!ManualBooking.RequestedDate.HasValue)
                ManualBooking.RequestedDate = GetMinimumManualBookingDate(overrideCutoff: false, requestedDate: null).ToDateTime(TimeOnly.MinValue);

            if (string.IsNullOrWhiteSpace(ManualBooking.RequestedTime))
                ManualBooking.RequestedTime = "AM";
        }

        private bool ValidateManualBookingInput()
        {
            var validationResults = new List<ValidationResult>();
            var validationContext = new ValidationContext(ManualBooking);

            if (Validator.TryValidateObject(ManualBooking, validationContext, validationResults, validateAllProperties: true))
                return true;

            foreach (var result in validationResults)
            {
                var members = result.MemberNames.Any()
                    ? result.MemberNames
                    : new[] { string.Empty };

                foreach (var memberName in members)
                {
                    var key = string.IsNullOrWhiteSpace(memberName)
                        ? string.Empty
                        : $"ManualBooking.{memberName}";
                    ModelState.AddModelError(key, result.ErrorMessage ?? "Invalid booking input.");
                }
            }

            return false;
        }

        private DateOnly GetMinimumManualBookingDate(bool overrideCutoff, DateOnly? requestedDate)
        {
            var (minDate, _) = _timeRules.GetAllowedDateRangeUtcNow();

            // Weekend/holiday inspections are admin-only and rare (not offered on
            // the public site); they follow the calendar-day cutoff instead.
            if (requestedDate is { } date && !_timeRules.IsBusinessDay(date))
                minDate = _timeRules.GetNonBusinessDayMinDateUtcNow();

            if (!overrideCutoff)
                return minDate;

            var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _timeRules.TimeZone);
            var tomorrow = DateOnly.FromDateTime(nowLocal.Date.AddDays(1));
            return tomorrow < minDate ? tomorrow : minDate;
        }

        private async Task LoadManualBookingTimesAsync()
        {
            AvailableManualTimes = new();

            if (!ManualBooking.RequestedDate.HasValue)
                return;

            var requestedDate = DateOnly.FromDateTime(ManualBooking.RequestedDate.Value);
            var minDate = GetMinimumManualBookingDate(ManualBooking.OverrideCutoff, requestedDate);
            var existingForDate = await _timeRules.GetExistingBookingsForLocalDateAsync(_db, requestedDate);
            AvailableManualTimes = _timeRules
                .GetAvailableSlotsForDate(requestedDate, existingForDate, minDateOverride: minDate, allowNonBusinessDays: true)
                .Select(t => t.ToString("HH:mm"))
                .ToList();

            if (ManualBooking.RequestedTime is not "AM" and not "PM" &&
                !string.IsNullOrWhiteSpace(ManualBooking.RequestedTime) &&
                !AvailableManualTimes.Contains(ManualBooking.RequestedTime, StringComparer.Ordinal))
            {
                ManualBooking.RequestedTime = string.Empty;
            }
        }
    }
}
