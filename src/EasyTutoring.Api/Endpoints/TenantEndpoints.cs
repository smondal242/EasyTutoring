using System.Globalization;
using EasyTutoring.Api.Auth;
using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Endpoints;

/// <summary>All endpoints under /api/centre/{slug}. Tenant + membership are resolved by TenantEndpointFilter.</summary>
public static class TenantEndpoints
{
    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/classes", GetClasses);
        g.MapPost("/classes", CreateClass);
        g.MapPut("/classes/{id:guid}", UpdateClass);
        g.MapPost("/classes/{id:guid}/delete", DeleteClass);
        g.MapGet("/calendar", GetCalendar);
        MapVenues(g);
        MapSubjects(g);
        g.MapGet("/teachers", GetTeachers);
        g.MapPost("/teachers", CreateTeacher);
        g.MapPost("/teachers/{id:guid}/invite", InviteTeacher);
        g.MapGet("/students", GetStudents);
        g.MapPost("/parents", InviteParent);
        g.MapPost("/classes/{id:guid}/enrol", Enrol);
        g.MapPost("/classes/{id:guid}/waitlist", JoinWaitlist);
        g.MapPost("/enrolments/{id:guid}/cancel", CancelEnrolment);
        g.MapPost("/waitlist/{id:guid}/accept", AcceptOffer);
        g.MapPost("/waitlist/{id:guid}/leave", LeaveWaitlist);
        g.MapGet("/notifications", GetNotifications);
        g.MapPost("/notifications/{id:guid}/read", MarkRead);
        g.MapPost("/notifications/read-all", MarkAllRead);
        g.MapGet("/analytics/summary", GetAnalytics);
        g.MapGet("/fees", GetFees);
        g.MapPost("/fees/enrolments/{id:guid}/payments", RecordPayment);
        g.MapPost("/fees/payments/{id:guid}/undo", UndoPayment);
        g.MapPost("/fees/parents/{userId:guid}/remind", RemindParent);
    }

    // ---------- Venues and rooms (owner only; the service enforces it too) ----------

    private static void MapVenues(RouteGroupBuilder g)
    {
        static IResult Http<T>(Res<T> r) => r.Outcome == Outcome.Ok ? Results.Ok(r.Value) : ToHttp(new Result(r.Outcome, null, r.Message));
        static IResult Created(Res<Guid> r) => r.Outcome == Outcome.Ok ? Results.Ok(new { id = r.Value, message = r.Message }) : ToHttp(new Result(r.Outcome, null, r.Message));
        g.MapGet("/venues", async (VenueService s, CancellationToken ct) => Http(await s.ListAsync(ct)));
        g.MapPost("/venues", async (SaveVenueDto dto, VenueService s, CancellationToken ct) => Created(await s.CreateVenueAsync(dto, ct)));
        g.MapPut("/venues/{id:guid}", async (Guid id, SaveVenueDto dto, VenueService s, CancellationToken ct) => ToHttp(await s.UpdateVenueAsync(id, dto, ct)));
        g.MapPost("/venues/{id:guid}/delete", async (Guid id, VenueService s, CancellationToken ct) => ToHttp(await s.DeleteVenueAsync(id, ct)));
        g.MapPost("/venues/{id:guid}/rooms", async (Guid id, SaveRoomDto dto, VenueService s, CancellationToken ct) => Created(await s.CreateRoomAsync(id, dto, ct)));
        g.MapPut("/rooms/{id:guid}", async (Guid id, SaveRoomDto dto, VenueService s, CancellationToken ct) => ToHttp(await s.UpdateRoomAsync(id, dto, ct)));
        g.MapPost("/rooms/{id:guid}/delete", async (Guid id, VenueService s, CancellationToken ct) => ToHttp(await s.DeleteRoomAsync(id, ct)));
    }

    // ---------- Subjects (owner only; the service enforces it too) ----------

    private static void MapSubjects(RouteGroupBuilder g)
    {
        g.MapGet("/subjects", async (SubjectService s, CancellationToken ct) =>
        {
            var r = await s.ListAsync(ct);
            return r.Outcome == Outcome.Ok ? Results.Ok(r.Value) : ToHttp(new Result(r.Outcome, null, r.Message));
        });
        g.MapPost("/subjects", async (SaveSubjectDto dto, SubjectService s, CancellationToken ct) =>
        {
            var r = await s.CreateAsync(dto, ct);
            return r.Outcome == Outcome.Ok ? Results.Ok(new { id = r.Value, message = r.Message }) : ToHttp(new Result(r.Outcome, null, r.Message));
        });
        g.MapPut("/subjects/{id:guid}", async (Guid id, SaveSubjectDto dto, SubjectService s, CancellationToken ct) => ToHttp(await s.UpdateAsync(id, dto, ct)));
        g.MapPost("/subjects/{id:guid}/delete", async (Guid id, SubjectService s, CancellationToken ct) => ToHttp(await s.DeleteAsync(id, ct)));
    }

    // ---------- Fees (owner) ----------

    private static async Task<IResult> GetFees(TenantContext tc, FeeService svc, CancellationToken ct)
        => OwnerOnly(tc) ?? Results.Ok(await svc.GetAsync(ct));

    private static async Task<IResult> RecordPayment(Guid id, RecordPaymentDto dto, TenantContext tc, FeeService svc, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        if (dto.Note?.Length > 500) return Err(400, "invalid", "The note can be at most 500 characters.");
        return ToHttp(await svc.RecordPaymentAsync(id, dto.AmountCents, dto.Note, ct));
    }

    private static async Task<IResult> UndoPayment(Guid id, TenantContext tc, FeeService svc, CancellationToken ct)
        => OwnerOnly(tc) ?? ToHttp(await svc.UndoPaymentAsync(id, ct));

    private static async Task<IResult> RemindParent(Guid userId, TenantContext tc, FeeService svc, IEmailSender email,
        ILoggerFactory logs, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        var (result, message) = await svc.RemindAsync(userId, ct);
        if (message is not null)
        {
            // Email in the background so the button responds instantly even if the mail server is slow or down.
            // The in-app alert is already saved, so the parent sees the reminder either way.
            var log = logs.CreateLogger("FeeReminders");
            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    await email.SendAsync(message.To, message.Subject, message.Body, timeout.Token);
                }
                catch (Exception ex) { log.LogError(ex, "Could not email fee reminder to {Email}", message.To); }
            }, CancellationToken.None);
        }
        return ToHttp(result);
    }

    private static IResult Err(int status, string code, string message)
        => Results.Json(new { code, message }, statusCode: status);

    private static IResult? OwnerOnly(TenantContext tc)
        => tc.IsOwner ? null : Err(403, "forbidden", "Only the centre owner can do this.");

    /// <summary>Owners may act for any student; parents only for their own children.</summary>
    private static async Task<bool> CanActForStudent(AppDbContext db, TenantContext tc, Guid studentId, CancellationToken ct)
        => tc.IsOwner
            ? await db.Students.AnyAsync(s => s.Id == studentId, ct)
            : await db.StudentGuardians.AnyAsync(g => g.StudentId == studentId && g.UserId == tc.UserId, ct);

    private static IResult ToHttp(Result r) => r.Outcome switch
    {
        Outcome.Ok => Results.Ok(new { id = r.Id, message = r.Message }),
        Outcome.NotFound => Err(404, "not_found", "Not found."),
        Outcome.Full => Err(409, "class_full", r.Message ?? "Class is full."),
        Outcome.SeatsAvailable => Err(409, "seats_available", r.Message ?? "Seats are available."),
        Outcome.Expired => Err(410, "offer_expired", r.Message ?? "Offer expired."),
        Outcome.Forbidden => Err(403, "forbidden", r.Message ?? "Only the centre owner can do this."),
        Outcome.Invalid => Err(400, "invalid", r.Message ?? "Check the form and try again."),
        _ => Err(409, "conflict", r.Message ?? "Conflict."),
    };

    // ---------- Classes ----------

    private static async Task<IResult> GetClasses(AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var series = await db.ClassSeries.AsNoTracking().Where(s => s.Status == ClassStatus.Active)
            .ToListAsync(ct);
        // Monday first, Sunday last (the enum starts the week on Sunday), then by start time.
        series = series.OrderBy(s => ((int)s.DayOfWeek + 6) % 7).ThenBy(s => s.StartTime).ThenBy(s => s.Title).ToList();
        var teachers = await db.Teachers.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var rooms = await db.LoadRoomInfoAsync(ct);
        var subjectNames = await db.LoadSubjectNamesAsync(ct);

        var enrolled = await db.Enrolments.Where(e => e.Status == EnrolmentStatus.Active)
            .GroupBy(e => e.SeriesId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var offers = await db.WaitlistEntries.Where(w => w.Status == WaitlistStatus.Offered && w.OfferExpiresAt > now)
            .GroupBy(w => w.SeriesId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var waiting = await db.WaitlistEntries.Where(w => w.Status == WaitlistStatus.Waiting)
            .GroupBy(w => w.SeriesId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);

        // What each of the caller's children is doing in each class (parents only).
        var mine = new Dictionary<Guid, List<MyClassStatus>>();
        if (!tc.IsOwner)
        {
            var kidIds = await db.StudentGuardians.Where(g => g.UserId == tc.UserId).Select(g => g.StudentId).ToListAsync(ct);
            var myEnrol = await db.Enrolments.AsNoTracking()
                .Where(e => kidIds.Contains(e.StudentId) && e.Status == EnrolmentStatus.Active).ToListAsync(ct);
            var myWait = await db.WaitlistEntries.AsNoTracking().Where(w => kidIds.Contains(w.StudentId)
                && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered)).ToListAsync(ct);
            foreach (var kid in kidIds)
                foreach (var s in series)
                {
                    var e = myEnrol.FirstOrDefault(x => x.StudentId == kid && x.SeriesId == s.Id);
                    var w = myWait.FirstOrDefault(x => x.StudentId == kid && x.SeriesId == s.Id);
                    MyClassStatus status =
                        e is not null ? new(kid, "enrolled", e.Id, null, null) :
                        w is { Status: WaitlistStatus.Offered } ? new(kid, "offered", null, w.Id, w.OfferExpiresAt) :
                        w is not null ? new(kid, "waitlisted", null, w.Id, null) :
                        new(kid, "none", null, null, null);
                    if (!mine.TryGetValue(s.Id, out var list)) mine[s.Id] = list = [];
                    list.Add(status);
                }
        }

        var result = series.Select(s =>
        {
            enrolled.TryGetValue(s.Id, out var en);
            offers.TryGetValue(s.Id, out var off);
            waiting.TryGetValue(s.Id, out var wt);
            teachers.TryGetValue(s.TeacherId, out var teacher);
            var where = s.RoomId is { } rid && rooms.TryGetValue(rid, out var info) ? info : null;
            return new ClassDto(s.Id, s.Title, s.SubjectId, subjectNames.GetValueOrDefault(s.SubjectId, ""), s.YearLevel,
                s.YearLevel is { } yl ? YearRules.Label(yl) : null, s.Description, s.TeacherId, teacher?.Name ?? "", teacher?.Bio,
                s.Capacity, en, SeatRules.SeatsLeft(s.Capacity, en, off), wt, s.PriceCents, s.PriceNote,
                s.DayOfWeek, s.StartTime.ToString("HH:mm"), s.DurationMinutes, s.StartDate, s.EndDate, where?.Label, s.RoomId, where?.VenueName, where?.Address,
                mine.TryGetValue(s.Id, out var m) ? m : []);
        });
        return Results.Ok(result);
    }

    /// <summary>Shared validation for create and edit. Returns the cleaned input, or an error message.</summary>
    private static (ClassInput? Input, string? Error) ValidateClass(string title, Guid subjectId, int? yearLevel, string? description,
        Guid teacherId, int capacity, int priceCents, string? priceNote, DayOfWeek day, string startTime,
        int durationMinutes, DateOnly startDate, DateOnly endDate, Guid? roomId)
    {
        if (string.IsNullOrWhiteSpace(title)) return (null, "Class name is required.");
        if (subjectId == Guid.Empty) return (null, "Choose a subject from the list.");
        if (yearLevel is not { } year) return (null, "Choose the year level this class teaches.");
        if (!YearRules.IsValid(year)) return (null, "Choose a year level from Kindergarten to Year 12.");
        if (capacity is < 1 or > 200) return (null, "Capacity must be between 1 and 200.");
        if (priceCents < 0) return (null, "Price cannot be negative.");
        if (durationMinutes is < 15 or > 480) return (null, "Duration must be 15 to 480 minutes.");
        if (!Enum.IsDefined(day)) return (null, "Choose a day of the week.");
        if (endDate < startDate) return (null, "End date must be after the start date.");
        if (endDate > startDate.AddDays(400)) return (null, "A class run can be at most 400 days long.");
        if (!TimeOnly.TryParse(startTime, CultureInfo.InvariantCulture, out var start)) return (null, "Start time must look like 16:30.");
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        return (new ClassInput(title.Trim(), subjectId, year, Clean(description), teacherId, capacity, priceCents,
            Clean(priceNote), day, start, durationMinutes, startDate, endDate, roomId), null);
    }

    private static async Task<IResult> CreateClass(CreateClassDto dto, AppDbContext db, TenantContext tc, VenueService venues,
        SubjectService subjects, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        var (input, error) = ValidateClass(dto.Title, dto.SubjectId, dto.YearLevel, dto.Description, dto.TeacherId, dto.Capacity, dto.PriceCents,
            dto.PriceNote, dto.DayOfWeek, dto.StartTime, dto.DurationMinutes, dto.StartDate, dto.EndDate, dto.RoomId);
        if (input is null) return Err(400, "invalid", error!);
        if (await subjects.CheckClassSubjectAsync(input.SubjectId, null, ct) is { } subjectProblem) return ToHttp(subjectProblem);
        if (await venues.CheckClassRoomAsync(input.RoomId, input.DayOfWeek, input.StartTime, input.DurationMinutes,
                input.StartDate, input.EndDate, null, ct) is { } roomProblem) return ToHttp(roomProblem);
        if (!await db.Teachers.AnyAsync(t => t.Id == input.TeacherId, ct)) return Err(400, "invalid", "Choose a teacher.");
        var start = input.StartTime;

        var series = new ClassSeries
        {
            Title = input.Title, SubjectId = input.SubjectId, YearLevel = input.YearLevel, Description = input.Description,
            TeacherId = input.TeacherId, Capacity = input.Capacity, PriceCents = input.PriceCents,
            PriceNote = input.PriceNote ?? "per term",
            DayOfWeek = input.DayOfWeek, StartTime = start, DurationMinutes = input.DurationMinutes,
            StartDate = input.StartDate, EndDate = input.EndDate, RoomId = input.RoomId
        };
        db.ClassSeries.Add(series);
        foreach (var (s, e) in SessionGenerator.Generate(series.DayOfWeek, start, series.DurationMinutes,
                     series.StartDate, series.EndDate, tc.TimeZoneId))
            db.ClassSessions.Add(new ClassSession { SeriesId = series.Id, StartsAt = s, EndsAt = e });
        db.DomainEvents.Add(new DomainEvent { Type = "ClassCreated", PayloadJson = $"{{\"id\":\"{series.Id}\"}}" });
        await db.SaveChangesAsync(ct);
        return Results.Created($"classes/{series.Id}", new { id = series.Id });
    }

    private static async Task<IResult> UpdateClass(Guid id, UpdateClassDto dto, TenantContext tc, ClassService svc, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        var (input, error) = ValidateClass(dto.Title, dto.SubjectId, dto.YearLevel, dto.Description, dto.TeacherId, dto.Capacity, dto.PriceCents,
            dto.PriceNote, dto.DayOfWeek, dto.StartTime, dto.DurationMinutes, dto.StartDate, dto.EndDate, dto.RoomId);
        if (input is null) return Err(400, "invalid", error!);
        if (dto.Note?.Length > 1000) return Err(400, "invalid", "The message to families can be at most 1000 characters.");
        return ToHttp(await svc.UpdateAsync(id, input, dto.Note, ct));
    }

    private static async Task<IResult> DeleteClass(Guid id, DeleteClassDto dto, TenantContext tc, ClassService svc, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        if (dto.Note?.Length > 1000) return Err(400, "invalid", "The message to families can be at most 1000 characters.");
        return ToHttp(await svc.DeleteAsync(id, dto.Note, ct));
    }

    private static async Task<IResult> GetCalendar(AppDbContext db, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var start = from ?? DateTimeOffset.UtcNow.AddDays(-1);
        var end = to ?? start.AddDays(28);
        if (end - start > TimeSpan.FromDays(120)) end = start.AddDays(120);

        var rooms = await db.LoadRoomInfoAsync(ct);
        var subjectNames = await db.LoadSubjectNamesAsync(ct);
        var rows = await (from s in db.ClassSessions.AsNoTracking()
                           join c in db.ClassSeries.AsNoTracking() on s.SeriesId equals c.Id
                           join t in db.Teachers.AsNoTracking() on c.TeacherId equals t.Id
                           where s.StartsAt >= start && s.StartsAt < end && c.Status == ClassStatus.Active
                           orderby s.StartsAt
                           select new { s, c, t.Name }).ToListAsync(ct);
        var items = rows.Select(x => new CalendarItemDto(x.s.Id, x.c.Id, x.c.Title, subjectNames.GetValueOrDefault(x.c.SubjectId, ""), x.Name, x.s.StartsAt, x.s.EndsAt,
            x.c.RoomId is { } rid && rooms.TryGetValue(rid, out var info) ? info.Label : null, x.s.Status.ToString()));
        return Results.Ok(items);
    }

    // ---------- Teachers ----------

    private static async Task<IResult> GetTeachers(AppDbContext db, TenantContext tc, CancellationToken ct)
        => Results.Ok(await (from t in db.Teachers.AsNoTracking()
                             join u in db.Users on t.UserId equals u.Id into users
                             from u in users.DefaultIfEmpty()
                             orderby t.Name
                             // Login emails are only shown to the owner.
                             select new TeacherDto(t.Id, t.Name, t.Bio, t.PhotoUrl, t.UserId != null, tc.IsOwner && u != null ? u.Email : null))
            .ToListAsync(ct));

    /// <summary>
    /// Links a teacher profile to a login (creating the user if needed) and emails a sign-in link.
    /// The owner can link their own account to a profile if they teach too.
    /// </summary>
    private static async Task<IResult> InviteTeacher(Guid id, InviteTeacherDto dto, AppDbContext db, TenantContext tc,
        MagicLinkService magicLink, HttpRequest req, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        if (string.IsNullOrWhiteSpace(dto.Email) || !dto.Email.Contains('@')) return Err(400, "invalid", "Enter a valid email.");
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (teacher is null) return Err(404, "not_found", "Teacher not found.");

        var email = dto.Email.Trim().ToLowerInvariant();
        var tenantId = tc.TenantId!.Value;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new AppUser { Email = email, Name = teacher.Name };
            db.Users.Add(user);
        }
        if (await db.Teachers.AnyAsync(t => t.UserId == user.Id && t.Id != id, ct))
            return Err(409, "conflict", "That email is already linked to another teacher.");
        var membership = await db.Memberships.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == user.Id, ct);
        if (membership is null)
            db.Memberships.Add(new Membership { TenantId = tenantId, UserId = user.Id, Role = Role.Teacher });
        else if (membership.Role == Role.Parent)
            return Err(409, "conflict", "That email belongs to a parent at this centre. Use a different email for teaching.");

        if (teacher.UserId is { } previous && previous != user.Id)
        {
            // Re-linking to a new email: the old login loses teacher access here unless it is the owner.
            var old = await db.Memberships.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == previous && m.Role == Role.Teacher, ct);
            if (old is not null) db.Memberships.Remove(old);
        }
        teacher.UserId = user.Id;
        await db.SaveChangesAsync(ct);
        await magicLink.SendAsync(email, req, ct);
        return Results.Ok(new { message = $"{teacher.Name} can now sign in with {email}. A sign-in link was sent." });
    }

    private static async Task<IResult> CreateTeacher(CreateTeacherDto dto, AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        if (string.IsNullOrWhiteSpace(dto.Name)) return Err(400, "invalid", "Teacher name is required.");
        var t = new Teacher { Name = dto.Name.Trim(), Bio = dto.Bio, PhotoUrl = dto.PhotoUrl };
        db.Teachers.Add(t);
        await db.SaveChangesAsync(ct);
        return Results.Created($"teachers/{t.Id}", new { id = t.Id });
    }

    // ---------- Students / parents ----------

    private static async Task<IResult> GetStudents(AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        var studentsQuery = db.Students.AsNoTracking().AsQueryable();
        if (!tc.IsOwner)
        {
            var mineIds = db.StudentGuardians.Where(g => g.UserId == tc.UserId).Select(g => g.StudentId);
            studentsQuery = studentsQuery.Where(s => mineIds.Contains(s.Id));
        }
        var students = await studentsQuery.OrderBy(s => s.FirstName).ToListAsync(ct);
        var ids = students.Select(s => s.Id).ToList();

        var series = await db.ClassSeries.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);
        var teachers = await db.Teachers.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var enrolments = await db.Enrolments.AsNoTracking()
            .Where(e => ids.Contains(e.StudentId) && e.Status == EnrolmentStatus.Active).ToListAsync(ct);
        var waits = await db.WaitlistEntries.AsNoTracking().Where(w => ids.Contains(w.StudentId)
            && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered)).ToListAsync(ct);
        var allWaiting = await db.WaitlistEntries.AsNoTracking().Where(w => w.Status == WaitlistStatus.Waiting)
            .Select(w => new { w.Id, w.SeriesId, w.JoinedAt }).ToListAsync(ct);

        var result = students.Select(s => new StudentDto(s.Id, s.FirstName, s.YearLevel,
            enrolments.Where(e => e.StudentId == s.Id && series.ContainsKey(e.SeriesId)).Select(e =>
            {
                var c = series[e.SeriesId];
                return new StudentEnrolmentDto(e.Id, c.Id, c.Title, c.DayOfWeek, c.StartTime.ToString("HH:mm"),
                    teachers.GetValueOrDefault(c.TeacherId, ""));
            }).ToList(),
            waits.Where(w => w.StudentId == s.Id && series.ContainsKey(w.SeriesId)).Select(w =>
            {
                int? position = w.Status == WaitlistStatus.Waiting
                    ? allWaiting.Where(x => x.SeriesId == w.SeriesId).OrderBy(x => x.JoinedAt).ThenBy(x => x.Id)
                        .Select((x, i) => (x.Id, Pos: i + 1)).FirstOrDefault(x => x.Id == w.Id).Pos
                    : null;
                return new StudentWaitlistDto(w.Id, w.SeriesId, series[w.SeriesId].Title, w.Status.ToString(),
                    position == 0 ? null : position, w.OfferExpiresAt);
            }).ToList()));
        return Results.Ok(result);
    }

    private static async Task<IResult> InviteParent(InviteParentDto dto, AppDbContext db, TenantContext tc,
        MagicLinkService magicLink, HttpRequest req, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        if (string.IsNullOrWhiteSpace(dto.Email) || !dto.Email.Contains('@')) return Err(400, "invalid", "Enter a valid email.");
        if (string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.StudentFirstName))
            return Err(400, "invalid", "Parent name and child's first name are required.");

        var email = dto.Email.Trim().ToLowerInvariant();
        var tenantId = tc.TenantId!.Value;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new AppUser { Email = email, Name = dto.Name.Trim() };
            db.Users.Add(user);
        }
        var membership = await db.Memberships.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == user.Id, ct);
        if (membership is null)
            db.Memberships.Add(new Membership { TenantId = tenantId, UserId = user.Id, Role = Role.Parent });
        else if (membership.Role != Role.Parent)
            return Err(409, "conflict", "That email belongs to staff at this centre.");

        var student = new Student { FirstName = dto.StudentFirstName.Trim(), YearLevel = dto.YearLevel };
        db.Students.Add(student);
        db.StudentGuardians.Add(new StudentGuardian { StudentId = student.Id, UserId = user.Id });
        await db.SaveChangesAsync(ct);

        await magicLink.SendAsync(email, req, ct);   // welcome + sign-in link
        return Results.Created($"students/{student.Id}", new { studentId = student.Id, userId = user.Id });
    }

    // ---------- Enrolment actions ----------

    private static async Task<IResult> Enrol(Guid id, StudentRefDto dto, AppDbContext db, TenantContext tc,
        EnrolmentService svc, CancellationToken ct)
        => await CanActForStudent(db, tc, dto.StudentId, ct)
            ? ToHttp(await svc.EnrolAsync(id, dto.StudentId, ct))
            : Err(404, "not_found", "Student not found.");

    private static async Task<IResult> JoinWaitlist(Guid id, StudentRefDto dto, AppDbContext db, TenantContext tc,
        EnrolmentService svc, CancellationToken ct)
        => await CanActForStudent(db, tc, dto.StudentId, ct)
            ? ToHttp(await svc.JoinWaitlistAsync(id, dto.StudentId, ct))
            : Err(404, "not_found", "Student not found.");

    private static async Task<IResult> CancelEnrolment(Guid id, AppDbContext db, TenantContext tc,
        EnrolmentService svc, CancellationToken ct)
    {
        var e = await db.Enrolments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null || !await CanActForStudent(db, tc, e.StudentId, ct)) return Err(404, "not_found", "Enrolment not found.");
        return ToHttp(await svc.CancelEnrolmentAsync(id, ct));
    }

    private static async Task<IResult> AcceptOffer(Guid id, AppDbContext db, TenantContext tc,
        EnrolmentService svc, CancellationToken ct)
    {
        var w = await db.WaitlistEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (w is null || !await CanActForStudent(db, tc, w.StudentId, ct)) return Err(404, "not_found", "Offer not found.");
        return ToHttp(await svc.AcceptOfferAsync(id, ct));
    }

    private static async Task<IResult> LeaveWaitlist(Guid id, AppDbContext db, TenantContext tc,
        EnrolmentService svc, CancellationToken ct)
    {
        var w = await db.WaitlistEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (w is null || !await CanActForStudent(db, tc, w.StudentId, ct)) return Err(404, "not_found", "Waitlist entry not found.");
        return ToHttp(await svc.LeaveWaitlistAsync(id, ct));
    }

    // ---------- Notifications ----------

    private static async Task<IResult> GetNotifications(AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        var items = await db.Notifications.AsNoTracking().Where(n => n.UserId == tc.UserId)
            .OrderByDescending(n => n.CreatedAt).Take(50)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.CreatedAt, n.ReadAt != null)).ToListAsync(ct);
        var unread = await db.Notifications.CountAsync(n => n.UserId == tc.UserId && n.ReadAt == null, ct);
        return Results.Ok(new { unread, items });
    }

    private static async Task<IResult> MarkRead(Guid id, AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == tc.UserId, ct);
        if (n is null) return Err(404, "not_found", "Not found.");
        n.ReadAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok();
    }

    private static async Task<IResult> MarkAllRead(AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        await db.Notifications.Where(n => n.UserId == tc.UserId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTimeOffset.UtcNow), ct);
        return Results.Ok();
    }

    // ---------- Analytics (owner) ----------

    private static async Task<IResult> GetAnalytics(AppDbContext db, TenantContext tc, CancellationToken ct)
    {
        if (OwnerOnly(tc) is { } denied) return denied;
        var now = DateTimeOffset.UtcNow;
        var series = await db.ClassSeries.AsNoTracking().Where(s => s.Status == ClassStatus.Active).ToListAsync(ct);
        var enrolled = await db.Enrolments.Where(e => e.Status == EnrolmentStatus.Active)
            .GroupBy(e => e.SeriesId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var waiting = await db.WaitlistEntries.Where(w => w.Status == WaitlistStatus.Waiting)
            .GroupBy(w => w.SeriesId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var offers = await db.WaitlistEntries.CountAsync(w => w.Status == WaitlistStatus.Offered && w.OfferExpiresAt > now, ct);

        var classes = series.Select(s =>
        {
            var en = enrolled.GetValueOrDefault(s.Id);
            return new ClassFillDto(s.Id, s.Title, s.Capacity, en, waiting.GetValueOrDefault(s.Id),
                s.Capacity == 0 ? 0 : Math.Round((double)en / s.Capacity, 3));
        }).OrderBy(c => c.FillRate).ToList();

        var seats = series.Sum(s => s.Capacity);
        var filled = classes.Sum(c => c.Enrolled);
        var emptyValue = series.Sum(s => Math.Max(0, s.Capacity - enrolled.GetValueOrDefault(s.Id)) * s.PriceCents);
        return Results.Ok(new AnalyticsSummaryDto(series.Count, seats, filled,
            seats == 0 ? 0 : Math.Round((double)filled / seats, 3), waiting.Values.Sum(), offers, emptyValue, classes));
    }
}
