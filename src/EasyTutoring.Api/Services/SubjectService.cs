using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

public static class SubjectExtensions
{
    /// <summary>Every subject of the current centre by id (a centre has a dozen at most, so one small query).</summary>
    public static async Task<Dictionary<Guid, string>> LoadSubjectNamesAsync(this AppDbContext db, CancellationToken ct)
        => await db.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
}

/// <summary>
/// The centre's list of subjects. Only the owner can see or change it; classes pick a subject from here, so a subject is
/// written one way everywhere ("Maths", never "Mathematics" too). A subject a class has used is archived rather than deleted.
/// A centre created by the platform starts empty and gets the default list the first time its owner opens the list.
/// </summary>
public sealed class SubjectService(AppDbContext db, TenantContext tenant, TimeProvider clock)
{
    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Res<IReadOnlyList<SubjectDto>>> ListAsync(CancellationToken ct)
    {
        if (!tenant.IsOwner) return Outcome.Forbidden;
        if (!await db.Subjects.AnyAsync(ct))
        {
            foreach (var n in SubjectRules.Defaults) db.Subjects.Add(new Subject { Name = n });
            await db.SaveChangesAsync(ct);
        }
        var subjects = await db.Subjects.AsNoTracking().OrderBy(s => s.Archived).ThenBy(s => s.Name).ToListAsync(ct);
        var used = await db.ClassSeries.AsNoTracking().Where(s => s.Status == ClassStatus.Active)
            .OrderBy(s => s.Title).Select(s => new { s.SubjectId, s.Title }).ToListAsync(ct);
        IReadOnlyList<SubjectDto> rows = subjects
            .Select(s => new SubjectDto(s.Id, s.Name, s.Archived, used.Where(u => u.SubjectId == s.Id).Select(u => u.Title).ToList()))
            .ToList();
        return new Res<IReadOnlyList<SubjectDto>>(Outcome.Ok, rows);
    }

    public async Task<Res<Guid>> CreateAsync(SaveSubjectDto dto, CancellationToken ct)
    {
        if (!tenant.IsOwner) return Outcome.Forbidden;
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var name = dto.Name.Trim();
        if (await NameTakenAsync(name, null, ct)) return new(Outcome.Conflict, Message: $"You already have a subject called \"{name}\".");

        var s = new Subject { Name = name };
        db.Subjects.Add(s);
        LogEvent("SubjectCreated", new { s.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, s.Id, $"{name} added.");
    }

    /// <summary>Renaming changes the name on every class that uses it, so nothing has to be fixed class by class.</summary>
    public async Task<Result> UpdateAsync(Guid id, SaveSubjectDto dto, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var s = await db.Subjects.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return new(Outcome.NotFound);
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var name = dto.Name.Trim();
        if (await NameTakenAsync(name, id, ct)) return new(Outcome.Conflict, Message: $"You already have a subject called \"{name}\".");

        s.Name = name;
        s.Archived = dto.Archived;
        LogEvent("SubjectUpdated", new { s.Id, s.Archived });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Subject saved.");
    }

    /// <summary>Deletes a subject no class has ever used. A subject used by a class (even a deleted one) is archived instead.</summary>
    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var s = await db.Subjects.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return new(Outcome.NotFound);
        var classes = await db.ClassSeries.CountAsync(c => c.SubjectId == id, ct);
        if (classes > 0)
            return new(Outcome.Conflict, Message: $"{(classes == 1 ? "A class has" : $"{classes} classes have")} used this subject, so it is kept for their history. Archive it instead.");

        db.Subjects.Remove(s);
        LogEvent("SubjectDeleted", new { s.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Subject deleted.");
    }

    /// <summary>
    /// Checks a class's subject choice. Null means fine. The subject must exist in this centre and not be archived
    /// (a class may keep an archived subject it already has).
    /// </summary>
    public async Task<Result?> CheckClassSubjectAsync(Guid subjectId, ClassSeries? existing, CancellationToken ct)
    {
        var s = await db.Subjects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == subjectId, ct);
        if (s is null) return new(Outcome.Invalid, Message: "Choose a subject from the list.");
        if (s.Archived && existing?.SubjectId != subjectId)
            return new(Outcome.Invalid, Message: $"{s.Name} is archived. Choose another subject, or restore it first.");
        return null;
    }

    private static string? Validate(SaveSubjectDto dto)
    {
        var name = dto.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return "Give the subject a name.";
        if (name.Length > SubjectRules.MaxNameLength) return $"The subject name can be at most {SubjectRules.MaxNameLength} characters.";
        return null;
    }

    private Task<bool> NameTakenAsync(string name, Guid? exceptId, CancellationToken ct)
        => db.Subjects.AnyAsync(s => s.Id != exceptId && s.Name.ToLower() == name.ToLower(), ct);

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
