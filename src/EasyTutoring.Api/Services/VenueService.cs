using System.Globalization;
using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>Where a class is held, shaped for display.</summary>
public sealed record RoomInfo(Guid RoomId, string RoomName, int? Capacity, Guid VenueId, string VenueName, string? Address)
{
    /// <summary>"Room 1 · Main centre" for cards and lists.</summary>
    public string Label => $"{RoomName} · {VenueName}";
    /// <summary>"Room 1 at Main centre, 12 Victoria Ave" for alerts.</summary>
    public string Sentence => $"{RoomName} at {VenueName}{(string.IsNullOrWhiteSpace(Address) ? "" : ", " + Address)}";
}

public static class RoomInfoExtensions
{
    /// <summary>Every room of the current centre by id (a centre has a handful, so one small query).</summary>
    public static async Task<Dictionary<Guid, RoomInfo>> LoadRoomInfoAsync(this AppDbContext db, CancellationToken ct)
        => await (from r in db.Rooms.AsNoTracking()
                  join v in db.Venues.AsNoTracking() on r.VenueId equals v.Id
                  select new RoomInfo(r.Id, r.Name, r.Capacity, v.Id, v.Name, v.Address)).ToDictionaryAsync(x => x.RoomId, ct);
}

/// <summary>
/// Venues and their rooms. Only the centre owner can see or change them; teachers and parents see where their
/// classes are held through the class itself. Classes pick a room from here, so locations are written one way everywhere.
/// A room cannot be removed once a class has used it (archive it instead), and two classes cannot share a room at overlapping times.
/// </summary>
public sealed class VenueService(AppDbContext db, TenantContext tenant, TimeProvider clock)
{
    private static readonly CultureInfo Au = CultureInfo.GetCultureInfo("en-AU");
    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Res<IReadOnlyList<VenueDto>>> ListAsync(CancellationToken ct)
    {
        if (!tenant.IsOwner) return Outcome.Forbidden;
        var venues = await db.Venues.AsNoTracking().OrderBy(v => v.Archived).ThenBy(v => v.Name).ToListAsync(ct);
        var rooms = await db.Rooms.AsNoTracking().OrderBy(r => r.Archived).ThenBy(r => r.Name).ToListAsync(ct);
        var used = await db.ClassSeries.AsNoTracking().Where(s => s.Status == ClassStatus.Active && s.RoomId != null)
            .OrderBy(s => s.Title).Select(s => new { RoomId = s.RoomId!.Value, s.Title }).ToListAsync(ct);

        var rows = venues.Select(v => new VenueDto(v.Id, v.Name, v.Address, v.Archived,
            rooms.Where(r => r.VenueId == v.Id)
                .Select(r => new RoomDto(r.Id, r.Name, r.Capacity, r.Archived, used.Where(u => u.RoomId == r.Id).Select(u => u.Title).ToList()))
                .ToList())).ToList();
        return new Res<IReadOnlyList<VenueDto>>(Outcome.Ok, rows);
    }

    // ---------- Venues ----------

    public async Task<Res<Guid>> CreateVenueAsync(SaveVenueDto dto, CancellationToken ct)
    {
        if (!tenant.IsOwner) return Outcome.Forbidden;
        if (ValidateVenue(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var name = dto.Name.Trim();
        if (await VenueNameTakenAsync(name, null, ct)) return new(Outcome.Conflict, Message: $"You already have a venue called \"{name}\".");

        var v = new Venue { Name = name, Address = Clean(dto.Address) };
        db.Venues.Add(v);
        LogEvent("VenueCreated", new { v.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, v.Id, "Venue added. Now add its rooms.");
    }

    public async Task<Result> UpdateVenueAsync(Guid id, SaveVenueDto dto, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var v = await db.Venues.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return new(Outcome.NotFound);
        if (ValidateVenue(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var name = dto.Name.Trim();
        if (await VenueNameTakenAsync(name, id, ct)) return new(Outcome.Conflict, Message: $"You already have a venue called \"{name}\".");

        v.Name = name;
        v.Address = Clean(dto.Address);
        v.Archived = dto.Archived;
        LogEvent("VenueUpdated", new { v.Id, v.Archived });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Venue saved.");
    }

    /// <summary>Deletes a venue nobody has used. Venues used by a class (even a deleted one) are archived instead.</summary>
    public async Task<Result> DeleteVenueAsync(Guid id, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var v = await db.Venues.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return new(Outcome.NotFound);
        var rooms = await db.Rooms.Where(r => r.VenueId == id).ToListAsync(ct);
        var ids = rooms.Select(r => r.Id).ToList();
        var classes = await db.ClassSeries.CountAsync(s => s.RoomId != null && ids.Contains(s.RoomId.Value), ct);
        if (classes > 0)
            return new(Outcome.Conflict, Message: $"{Classes(classes)} used this venue, so it is kept for their history. Archive it instead.");

        db.Rooms.RemoveRange(rooms);
        db.Venues.Remove(v);
        LogEvent("VenueDeleted", new { v.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Venue deleted.");
    }

    // ---------- Rooms ----------

    public async Task<Res<Guid>> CreateRoomAsync(Guid venueId, SaveRoomDto dto, CancellationToken ct)
    {
        if (!tenant.IsOwner) return Outcome.Forbidden;
        if (!await db.Venues.AnyAsync(v => v.Id == venueId, ct)) return Outcome.NotFound;
        if (ValidateRoom(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var name = dto.Name.Trim();
        if (await RoomNameTakenAsync(venueId, name, null, ct)) return new(Outcome.Conflict, Message: $"This venue already has a room called \"{name}\".");

        var r = new Room { VenueId = venueId, Name = name, Capacity = dto.Capacity };
        db.Rooms.Add(r);
        LogEvent("RoomCreated", new { r.Id, venueId });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, r.Id, "Room added.");
    }

    public async Task<Result> UpdateRoomAsync(Guid id, SaveRoomDto dto, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var r = await db.Rooms.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return new(Outcome.NotFound);
        if (ValidateRoom(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var name = dto.Name.Trim();
        if (await RoomNameTakenAsync(r.VenueId, name, id, ct)) return new(Outcome.Conflict, Message: $"This venue already has a room called \"{name}\".");

        r.Name = name;
        r.Capacity = dto.Capacity;
        r.Archived = dto.Archived;
        LogEvent("RoomUpdated", new { r.Id, r.Archived });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Room saved.");
    }

    public async Task<Result> DeleteRoomAsync(Guid id, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var r = await db.Rooms.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return new(Outcome.NotFound);
        var classes = await db.ClassSeries.CountAsync(s => s.RoomId == id, ct);
        if (classes > 0)
            return new(Outcome.Conflict, Message: $"{Classes(classes)} used this room, so it is kept for their history. Archive it instead.");

        db.Rooms.Remove(r);
        LogEvent("RoomDeleted", new { r.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Room deleted.");
    }

    // ---------- Used by classes ----------

    /// <summary>
    /// Checks a class's room choice. Null means fine. The room must exist and not be archived (a class may keep an archived room
    /// it already has), and no other active class may hold it at an overlapping time. The clash check only runs when the room,
    /// time or dates actually changed, so editing a fee never fails because of an old clash.
    /// </summary>
    public async Task<Result?> CheckClassRoomAsync(Guid? roomId, DayOfWeek day, TimeOnly start, int minutes,
        DateOnly from, DateOnly to, ClassSeries? existing, CancellationToken ct)
    {
        if (roomId is not { } rid) return null;
        var info = await (from r in db.Rooms.AsNoTracking()
                          join v in db.Venues.AsNoTracking() on r.VenueId equals v.Id
                          where r.Id == rid
                          select new { Room = new RoomInfo(r.Id, r.Name, r.Capacity, v.Id, v.Name, v.Address), r.Archived, VenueArchived = v.Archived })
            .FirstOrDefaultAsync(ct);
        if (info is null) return new(Outcome.Invalid, Message: "Choose a room from the list.");

        var roomChanged = existing?.RoomId != rid;
        if (roomChanged && (info.Archived || info.VenueArchived))
            return new(Outcome.Invalid, Message: $"{info.Room.Label} is archived. Choose another room, or restore it first.");

        var slotChanged = existing is null || roomChanged || existing.DayOfWeek != day || existing.StartTime != start
                          || existing.DurationMinutes != minutes || existing.StartDate != from || existing.EndDate != to;
        if (!slotChanged) return null;

        var others = await db.ClassSeries.AsNoTracking()
            .Where(s => s.RoomId == rid && s.Status == ClassStatus.Active && (existing == null || s.Id != existing.Id)).ToListAsync(ct);
        var clash = others.FirstOrDefault(o => RoomRules.Clashes(day, start, minutes, from, to,
            o.DayOfWeek, o.StartTime, o.DurationMinutes, o.StartDate, o.EndDate));
        if (clash is null) return null;
        var end = start.AddMinutes(minutes);
        return new(Outcome.Conflict, Message: $"{info.Room.Label} is already used by {clash.Title} on {clash.DayOfWeek}s " +
            $"{Time(clash.StartTime)} to {Time(clash.StartTime.AddMinutes(clash.DurationMinutes))}, which overlaps {day}s {Time(start)} to {Time(end)}. Choose another room or time.");
    }

    // ---------- internals ----------

    private static string Time(TimeOnly t) => t.ToString("h:mm tt", Au).ToLowerInvariant();
    private static string Classes(int n) => n == 1 ? "A class has" : $"{n} classes have";
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? ValidateVenue(SaveVenueDto dto)
    {
        var name = dto.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return "Give the venue a name.";
        if (name.Length > 100) return "The venue name can be at most 100 characters.";
        if (dto.Address?.Trim().Length > 300) return "The address can be at most 300 characters.";
        return null;
    }

    private static string? ValidateRoom(SaveRoomDto dto)
    {
        var name = dto.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return "Give the room a name.";
        if (name.Length > 100) return "The room name can be at most 100 characters.";
        if (dto.Capacity is < 1 or > 500) return "Room capacity must be between 1 and 500, or left empty.";
        return null;
    }

    private Task<bool> VenueNameTakenAsync(string name, Guid? exceptId, CancellationToken ct)
        => db.Venues.AnyAsync(v => v.Id != exceptId && v.Name.ToLower() == name.ToLower(), ct);

    private Task<bool> RoomNameTakenAsync(Guid venueId, string name, Guid? exceptId, CancellationToken ct)
        => db.Rooms.AnyAsync(r => r.VenueId == venueId && r.Id != exceptId && r.Name.ToLower() == name.ToLower(), ct);

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
