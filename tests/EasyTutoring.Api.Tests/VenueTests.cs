using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

/// <summary>Venues and rooms: owner-only management, and classes choosing a room.</summary>
[Collection("db")]
public class VenueTests(DbFixture fx)
{
    private static string Unique(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..Math.Min(30, prefix.Length + 9)];

    private AsyncServiceScope Owner() => fx.Scope(fx.TenantA, role: Role.Owner);
    private static VenueService Venues(AsyncServiceScope s) => s.ServiceProvider.GetRequiredService<VenueService>();

    /// <summary>A venue with two rooms, made through the service (so the test also covers creating).</summary>
    private async Task<(Guid VenueId, Guid RoomA, Guid RoomB)> MakeVenue(int? capacityA = 10)
    {
        await using var scope = Owner();
        var svc = Venues(scope);
        var v = await svc.CreateVenueAsync(new(Unique("Venue"), "1 Test St", false), default);
        Assert.Equal(Outcome.Ok, v.Outcome);
        var a = await svc.CreateRoomAsync(v.Value, new("Room A", capacityA, false), default);
        var b = await svc.CreateRoomAsync(v.Value, new("Room B", null, false), default);
        return (v.Value, a.Value, b.Value);
    }

    /// <summary>A class (Tuesdays 4 to 5pm, Feb to Apr 2027) in tenant A, optionally in a room.</summary>
    private async Task<ClassSeries> MakeClass(Guid? roomId, DayOfWeek day = DayOfWeek.Tuesday, int hour = 16, int minutes = 60,
        ClassStatus status = ClassStatus.Active)
    {
        await using var db = fx.OwnerDb();
        var teacher = await db.Teachers.IgnoreQueryFilters().Where(t => t.TenantId == fx.TenantA).FirstAsync();
        var s = new ClassSeries
        {
            TenantId = fx.TenantA, Title = Unique("Venue class"), SubjectId = await fx.SubjectIdAsync(fx.TenantA), YearLevel = 5, TeacherId = teacher.Id, Capacity = 6,
            DayOfWeek = day, StartTime = new TimeOnly(hour, 0), DurationMinutes = minutes, RoomId = roomId, Status = status,
            StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 4, 30)
        };
        db.ClassSeries.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    private static ClassInput Input(ClassSeries s) => new(s.Title, s.SubjectId, s.YearLevel ?? 5, s.Description, s.TeacherId, s.Capacity, s.PriceCents,
        s.PriceNote, s.DayOfWeek, s.StartTime, s.DurationMinutes, s.StartDate, s.EndDate, s.RoomId);

    [SkippableFact]
    public async Task Only_the_owner_can_see_or_change_venues_and_rooms()
    {
        fx.RequireDocker();
        var (venue, room, _) = await MakeVenue();
        foreach (var role in new[] { Role.Teacher, Role.Parent })
        {
            await using var scope = fx.Scope(fx.TenantA, role: role);
            var svc = Venues(scope);
            Assert.Equal(Outcome.Forbidden, (await svc.ListAsync(default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.CreateVenueAsync(new("Nope", null, false), default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.UpdateVenueAsync(venue, new("Renamed", null, false), default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.DeleteVenueAsync(venue, default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.CreateRoomAsync(venue, new("Nope", null, false), default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.UpdateRoomAsync(room, new("Renamed", null, false), default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.DeleteRoomAsync(room, default)).Outcome);
        }
        await using var db = fx.OwnerDb();
        Assert.Equal("Room A", (await db.Rooms.IgnoreQueryFilters().SingleAsync(r => r.Id == room)).Name);   // untouched
    }

    [SkippableFact]
    public async Task Names_are_checked_and_unique_and_used_rooms_cannot_be_deleted()
    {
        fx.RequireDocker();
        var (venue, roomA, roomB) = await MakeVenue();
        await using (var scope = Owner())
        {
            var svc = Venues(scope);
            Assert.Equal(Outcome.Invalid, (await svc.CreateVenueAsync(new("  ", null, false), default)).Outcome);
            Assert.Equal(Outcome.Invalid, (await svc.CreateRoomAsync(venue, new("Room C", 0, false), default)).Outcome);
            Assert.Equal(Outcome.Conflict, (await svc.CreateRoomAsync(venue, new("room a", null, false), default)).Outcome);      // same name, any case
            Assert.Equal(Outcome.Conflict, (await svc.UpdateRoomAsync(roomB, new("ROOM A", null, false), default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await svc.CreateRoomAsync(Guid.NewGuid(), new("Room Z", null, false), default)).Outcome);

            var listed = (await svc.ListAsync(default)).Value!.Single(v => v.Id == venue);
            Assert.Equal(["Room A", "Room B"], listed.Rooms.Select(r => r.Name).ToArray());
        }

        var cls = await MakeClass(roomA);
        await using (var scope = Owner())
        {
            var svc = Venues(scope);
            var listed = (await svc.ListAsync(default)).Value!.Single(v => v.Id == venue);
            Assert.Equal([cls.Title], listed.Rooms.Single(r => r.Id == roomA).UsedBy);                  // shows what uses it

            Assert.Equal(Outcome.Conflict, (await svc.DeleteRoomAsync(roomA, default)).Outcome);        // used: archive instead
            Assert.Equal(Outcome.Conflict, (await svc.DeleteVenueAsync(venue, default)).Outcome);
            Assert.Equal(Outcome.Ok, (await svc.UpdateRoomAsync(roomA, new("Room A", 10, true), default)).Outcome);   // archive works
            Assert.Equal(Outcome.Ok, (await svc.DeleteRoomAsync(roomB, default)).Outcome);              // unused: can go
        }
        await using (var db = fx.OwnerDb())
        {
            await db.ClassSeries.IgnoreQueryFilters().Where(s => s.Id == cls.Id).ExecuteDeleteAsync();   // tidy up, then the venue is free
            await using var scope = Owner();
            Assert.Equal(Outcome.Ok, (await Venues(scope).DeleteVenueAsync(venue, default)).Outcome);
            Assert.False(await db.Rooms.IgnoreQueryFilters().AnyAsync(r => r.VenueId == venue));       // its rooms went with it
        }
    }

    [SkippableFact]
    public async Task A_class_cannot_pick_an_unknown_other_centres_or_archived_room()
    {
        fx.RequireDocker();
        var (venue, roomA, _) = await MakeVenue();
        Guid otherCentreRoom;
        await using (var db = fx.OwnerDb())
        {
            var v = new Venue { TenantId = fx.TenantB, Name = Unique("Other venue") };
            var r = new Room { TenantId = fx.TenantB, VenueId = v.Id, Name = "Their room" };
            db.Venues.Add(v); db.Rooms.Add(r);
            await db.SaveChangesAsync();
            otherCentreRoom = r.Id;
        }
        var cls = await MakeClass(null);
        await using (var scope = Owner())
        {
            var svc = Venues(scope);
            Task<Result?> Check(Guid? room) => svc.CheckClassRoomAsync(room, cls.DayOfWeek, cls.StartTime, 60, cls.StartDate, cls.EndDate, cls, default);
            Assert.Null(await Check(null));                                                                 // no room is fine
            Assert.Equal(Outcome.Invalid, (await Check(Guid.NewGuid()))!.Outcome);
            Assert.Equal(Outcome.Invalid, (await Check(otherCentreRoom))!.Outcome);                         // another centre's room is invisible here
            Assert.Null(await Check(roomA));

            await svc.UpdateRoomAsync(roomA, new("Room A", 10, true), default);
            Assert.Equal(Outcome.Invalid, (await Check(roomA))!.Outcome);                                   // archived: not for new use
        }
    }

    [SkippableFact]
    public async Task Two_classes_cannot_share_a_room_at_overlapping_times_but_back_to_back_is_fine()
    {
        fx.RequireDocker();
        var (_, roomA, roomB) = await MakeVenue();
        var first = await MakeClass(roomA);                                                                 // Tuesdays 4-5pm in Room A
        var later = await MakeClass(null, hour: 17);                                                        // Tuesdays 5-6pm, no room yet
        var overlapping = await MakeClass(null, hour: 16, minutes: 30);
        var otherDay = await MakeClass(null, day: DayOfWeek.Wednesday);

        await using var scope = Owner();
        var classes = scope.ServiceProvider.GetRequiredService<ClassService>();

        var clash = await classes.UpdateAsync(overlapping.Id, Input(overlapping) with { RoomId = roomA }, null, default);
        Assert.Equal(Outcome.Conflict, clash.Outcome);
        Assert.Contains(first.Title, clash.Message);                                                        // says what is in the way

        Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(later.Id, Input(later) with { RoomId = roomA }, null, default)).Outcome);        // starts as the other ends
        Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(otherDay.Id, Input(otherDay) with { RoomId = roomA }, null, default)).Outcome);   // different day
        Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(overlapping.Id, Input(overlapping) with { RoomId = roomB }, null, default)).Outcome);   // different room

        // Moving a class into a busy slot is caught too.
        var move = await classes.UpdateAsync(later.Id, Input(later) with { RoomId = roomA, StartTime = new TimeOnly(16, 30) }, null, default);
        Assert.Equal(Outcome.Conflict, move.Outcome);
    }

    [SkippableFact]
    public async Task An_old_clash_does_not_block_unrelated_edits_and_deleted_classes_free_their_room()
    {
        fx.RequireDocker();
        var (_, roomA, _) = await MakeVenue();
        var a = await MakeClass(roomA);
        var b = await MakeClass(roomA);                                                                     // already clashing, e.g. carried over from old data
        await using (var scope = Owner())
        {
            var classes = scope.ServiceProvider.GetRequiredService<ClassService>();
            Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(b.Id, Input(b) with { PriceCents = 5000 }, null, default)).Outcome);   // fee only
            Assert.Equal(Outcome.Conflict, (await classes.UpdateAsync(b.Id, Input(b) with { DurationMinutes = 90 }, null, default)).Outcome);   // touches the slot

            Assert.Equal(Outcome.Ok, (await classes.DeleteAsync(a.Id, null, default)).Outcome);             // class deleted: its room is free again
            Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(b.Id, Input(b) with { DurationMinutes = 90 }, null, default)).Outcome);
        }
    }

    [SkippableFact]
    public async Task Changing_a_classes_room_tells_families_where_it_is_now()
    {
        fx.RequireDocker();
        var (_, roomA, roomB) = await MakeVenue();
        var cls = await MakeClass(roomA);
        Guid parent;
        await using (var db = fx.OwnerDb())
        {
            parent = await db.Memberships.Where(m => m.TenantId == fx.TenantA && m.Role == Role.Parent).Select(m => m.UserId).FirstAsync();
            var kid = new Student { TenantId = fx.TenantA, FirstName = "Roomy" };
            db.Students.Add(kid);
            db.StudentGuardians.Add(new StudentGuardian { TenantId = fx.TenantA, StudentId = kid.Id, UserId = parent });
            db.Enrolments.Add(new Enrolment { TenantId = fx.TenantA, StudentId = kid.Id, SeriesId = cls.Id });
            await db.SaveChangesAsync();
        }
        await using (var scope = Owner())
            Assert.Equal(Outcome.Ok, (await scope.ServiceProvider.GetRequiredService<ClassService>()
                .UpdateAsync(cls.Id, Input(cls) with { RoomId = roomB }, null, default)).Outcome);

        await using var check = fx.OwnerDb();
        var alert = await check.Notifications.IgnoreQueryFilters()
            .Where(n => n.UserId == parent && n.Type == "class_updated" && n.Title.Contains(cls.Title)).OrderByDescending(n => n.CreatedAt).FirstAsync();
        Assert.Contains("Room B at Venue", alert.Body);
        Assert.Contains("1 Test St", alert.Body);                                                           // the address is in the alert
    }
}
