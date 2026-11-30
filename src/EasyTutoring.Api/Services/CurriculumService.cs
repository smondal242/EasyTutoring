using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>
/// Curricula are owned by a teacher (the owner can see and edit all). A class follows one curriculum;
/// several classes can share one, and each class tracks its own progress through it.
/// </summary>
public sealed class CurriculumService(AppDbContext db, TenantContext tenant, TimeProvider clock, TeachingAccess access)
{
    public const int MaxTopics = 200;

    public async Task<Res<IReadOnlyList<CurriculumSummaryDto>>> ListAsync(CancellationToken ct)
    {
        if (!await access.CanTeachAnythingAsync(ct)) return Outcome.Forbidden;
        var me = await access.MyTeacherIdAsync(ct);
        var list = await (from c in db.Curricula
                          join t in db.Teachers on c.TeacherId equals t.Id
                          where access.IsOwner || c.TeacherId == me
                          orderby c.Title
                          select new { c, TeacherName = t.Name }).AsNoTracking().ToListAsync(ct);
        var ids = list.Select(x => x.c.Id).ToList();
        var counts = await db.CurriculumTopics.Where(t => ids.Contains(t.CurriculumId)).GroupBy(t => t.CurriculumId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var usedBy = await UsedByAsync(ids, ct);
        return new Res<IReadOnlyList<CurriculumSummaryDto>>(Outcome.Ok, list.Select(x => new CurriculumSummaryDto(
            x.c.Id, x.c.Title, x.c.Subject, x.c.Description, x.c.TeacherId, x.TeacherName, access.IsOwner || x.c.TeacherId == me,
            counts.GetValueOrDefault(x.c.Id), usedBy.GetValueOrDefault(x.c.Id) ?? [])).ToList());
    }

    public async Task<Res<CurriculumDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await db.Curricula.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null || !await CanSeeAsync(c, ct)) return Outcome.NotFound;
        return new Res<CurriculumDetailDto>(Outcome.Ok, await DetailAsync(c, ct));
    }

    public async Task<Res<Guid>> CreateAsync(SaveCurriculumDto dto, CancellationToken ct)
    {
        var me = await access.MyTeacherIdAsync(ct);
        if (!access.IsOwner && me is null) return Outcome.Forbidden;
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);
        // A teacher always owns what they create; the owner can create one for any teacher.
        var ownerTeacher = access.IsOwner ? dto.TeacherId ?? me : me;
        if (ownerTeacher is null || !await db.Teachers.AnyAsync(t => t.Id == ownerTeacher, ct))
            return new(Outcome.Invalid, Message: "Choose the teacher who owns this curriculum.");

        var c = new Curriculum
        {
            TeacherId = ownerTeacher.Value, Title = dto.Title.Trim(), Subject = (dto.Subject ?? "").Trim(),
            Description = Clean(dto.Description), CreatedAt = clock.GetUtcNow()
        };
        db.Curricula.Add(c);
        var position = 1;
        foreach (var t in dto.Topics ?? [])
            db.CurriculumTopics.Add(new CurriculumTopic
            {
                CurriculumId = c.Id, Position = position++, Title = t.Title.Trim(), Details = Clean(t.Details), PlannedWeek = t.PlannedWeek
            });
        LogEvent("CurriculumCreated", new { c.Id, topics = position - 1 });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, c.Id, $"{c.Title} created.");
    }

    /// <summary>Saves details and the full ordered topic list. Topics left out are removed (with their progress).</summary>
    public async Task<Result> UpdateAsync(Guid id, SaveCurriculumDto dto, CancellationToken ct)
    {
        var c = await db.Curricula.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null || !await CanSeeAsync(c, ct)) return new(Outcome.NotFound);
        if (!await access.CanEditCurriculumAsync(c, ct)) return new(Outcome.Forbidden, Message: "Only the teacher who owns this curriculum can change it.");
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);

        c.Title = dto.Title.Trim();
        c.Subject = (dto.Subject ?? "").Trim();
        c.Description = Clean(dto.Description);
        if (access.IsOwner && dto.TeacherId is { } newOwner && newOwner != c.TeacherId)
        {
            if (!await db.Teachers.AnyAsync(t => t.Id == newOwner, ct)) return new(Outcome.Invalid, Message: "Choose a teacher.");
            c.TeacherId = newOwner;
        }

        if (dto.Topics is { } topics)
        {
            var existing = await db.CurriculumTopics.Where(t => t.CurriculumId == id).ToListAsync(ct);
            var keep = topics.Where(t => t.Id is not null).Select(t => t.Id!.Value).ToHashSet();
            if (keep.Any(k => existing.All(e => e.Id != k))) return new(Outcome.Invalid, Message: "Some topics do not belong to this curriculum.");
            var removed = existing.Where(e => !keep.Contains(e.Id)).ToList();
            if (removed.Count > 0)
            {
                var removedIds = removed.Select(r => r.Id).ToList();
                await DeleteTopicFilesAsync(removedIds, ct);
                await db.TopicProgress.Where(p => removedIds.Contains(p.TopicId)).ExecuteDeleteAsync(ct);
                db.CurriculumTopics.RemoveRange(removed);
            }
            var position = 1;
            foreach (var t in topics)
            {
                var row = t.Id is { } tid ? existing.First(e => e.Id == tid) : null;
                if (row is null) { row = new CurriculumTopic { CurriculumId = id }; db.CurriculumTopics.Add(row); }
                row.Position = position++;
                row.Title = t.Title.Trim();
                row.Details = Clean(t.Details);
                row.PlannedWeek = t.PlannedWeek;
            }
        }
        LogEvent("CurriculumUpdated", new { c.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, c.Id, $"{c.Title} saved.");
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        var c = await db.Curricula.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null || !await CanSeeAsync(c, ct)) return new(Outcome.NotFound);
        if (!await access.CanEditCurriculumAsync(c, ct)) return new(Outcome.Forbidden, Message: "Only the teacher who owns this curriculum can delete it.");
        var used = (await UsedByAsync([id], ct)).GetValueOrDefault(id) ?? [];
        if (used.Count > 0)
            return new(Outcome.Conflict, Message: $"Still used by {string.Join(", ", used)}. Choose another curriculum for those classes first.");
        var topicIds = await db.CurriculumTopics.Where(t => t.CurriculumId == id).Select(t => t.Id).ToListAsync(ct);
        await DeleteTopicFilesAsync(topicIds, ct);
        await db.TopicProgress.Where(p => topicIds.Contains(p.TopicId)).ExecuteDeleteAsync(ct);
        await db.CurriculumTopics.Where(t => t.CurriculumId == id).ExecuteDeleteAsync(ct);
        db.Curricula.Remove(c);
        LogEvent("CurriculumDeleted", new { c.Id });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, $"{c.Title} deleted.");
    }

    /// <summary>Sets (or clears) the curriculum a class follows. Teachers can only use their own curricula.</summary>
    public async Task<Result> AssignAsync(Guid seriesId, Guid? curriculumId, CancellationToken ct)
    {
        var series = await access.TeachableSeriesAsync(seriesId, ct);
        if (series is null) return new(Outcome.NotFound);
        if (curriculumId is { } cid)
        {
            var c = await db.Curricula.FirstOrDefaultAsync(x => x.Id == cid, ct);
            if (c is null || !await access.CanEditCurriculumAsync(c, ct)) return new(Outcome.Invalid, Message: "Choose one of your curricula.");
        }
        series.CurriculumId = curriculumId;
        LogEvent("CurriculumAssigned", new { seriesId, curriculumId });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, seriesId, curriculumId is null ? "Curriculum removed from the class." : "Curriculum set for this class.");
    }

    // ---- internals ----

    private async Task<bool> CanSeeAsync(Curriculum c, CancellationToken ct)
        => access.IsOwner || (await access.MyTeacherIdAsync(ct) is { } me && c.TeacherId == me);

    private async Task<CurriculumDetailDto> DetailAsync(Curriculum c, CancellationToken ct)
    {
        var teacher = await db.Teachers.Where(t => t.Id == c.TeacherId).Select(t => t.Name).FirstAsync(ct);
        var topicRows = await db.CurriculumTopics.AsNoTracking().Where(t => t.CurriculumId == c.Id).OrderBy(t => t.Position).ToListAsync(ct);
        var ids = topicRows.Select(t => t.Id).ToList();
        var files = (await db.Attachments.AsNoTracking().Where(a => a.TopicId != null && ids.Contains(a.TopicId.Value))
                .OrderBy(a => a.UploadedAt).Select(a => new { TopicId = a.TopicId!.Value, Dto = new AttachmentDto(a.Id, a.FileName, a.SizeBytes) })
                .ToListAsync(ct))
            .GroupBy(x => x.TopicId).ToDictionary(g => g.Key, g => (IReadOnlyList<AttachmentDto>)g.Select(x => x.Dto).ToList());
        var topics = topicRows.Select(t => new TopicRowDto(t.Id, t.Position, t.Title, t.Details, t.PlannedWeek, null, null,
            files.GetValueOrDefault(t.Id) ?? [])).ToList();
        return new CurriculumDetailDto(c.Id, c.Title, c.Subject, c.Description, c.TeacherId, teacher,
            await access.CanEditCurriculumAsync(c, ct), topics, (await UsedByAsync([c.Id], ct)).GetValueOrDefault(c.Id) ?? []);
    }

    private async Task<Dictionary<Guid, List<string>>> UsedByAsync(List<Guid> ids, CancellationToken ct)
        => (await db.ClassSeries.Where(s => s.CurriculumId != null && ids.Contains(s.CurriculumId.Value) && s.Status == ClassStatus.Active)
                .Select(s => new { Id = s.CurriculumId!.Value, s.Title }).ToListAsync(ct))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Select(x => x.Title).OrderBy(x => x).ToList());

    /// <summary>Topic resources (and their bytes) go with the topic.</summary>
    private async Task DeleteTopicFilesAsync(List<Guid> topicIds, CancellationToken ct)
    {
        var fileIds = await db.Attachments.Where(a => a.TopicId != null && topicIds.Contains(a.TopicId.Value)).Select(a => a.Id).ToListAsync(ct);
        if (fileIds.Count == 0) return;
        await db.AttachmentBlobs.Where(b => fileIds.Contains(b.Id)).ExecuteDeleteAsync(ct);
        await db.Attachments.Where(a => fileIds.Contains(a.Id)).ExecuteDeleteAsync(ct);
    }

    private static string? Validate(SaveCurriculumDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title)) return "Give the curriculum a name.";
        if (dto.Title.Length > 200) return "The name can be at most 200 characters.";
        var topics = dto.Topics ?? [];
        if (topics.Count > MaxTopics) return $"A curriculum can have at most {MaxTopics} topics.";
        if (topics.Any(t => string.IsNullOrWhiteSpace(t.Title))) return "Every topic needs a title.";
        if (topics.Any(t => t.Title.Length > 200 || t.Details?.Length > 4000)) return "A topic title or its details are too long.";
        if (topics.Any(t => t.PlannedWeek is < 1 or > 60)) return "Planned week must be between 1 and 60.";
        if (topics.Where(t => t.Id != null).GroupBy(t => t.Id).Any(g => g.Count() > 1)) return "A topic appears twice.";
        return null;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent
        {
            Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = clock.GetUtcNow(), TenantId = tenant.TenantId ?? Guid.Empty
        });
}
