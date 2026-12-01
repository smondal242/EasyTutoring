using EasyTutoring.Api.Services;
using Microsoft.Net.Http.Headers;

namespace EasyTutoring.Api.Endpoints;

/// <summary>
/// Teaching endpoints under /api/centre/{slug}. Access rules live in <see cref="TeachingAccess"/>:
/// owner = every class, teacher = their own classes, parent = read-only for their children's classes.
/// </summary>
public static class TeachingEndpoints
{
    public static void Map(RouteGroupBuilder g)
    {
        var teach = g.MapGroup("/teach");
        teach.MapGet("/overview", async (TeachingService s, CancellationToken ct) => Http(await s.OverviewAsync(ct)));
        teach.MapGet("/classes/{id:guid}", async (Guid id, TeachingService s, CancellationToken ct) => Http(await s.ClassAsync(id, ct)));
        teach.MapPost("/classes/{id:guid}/homework", async (Guid id, SaveHomeworkDto dto, TeachingService s, CancellationToken ct) =>
            Http(await s.CreateHomeworkAsync(id, dto, null, ct)));
        teach.MapPut("/homework/{id:guid}", async (Guid id, SaveHomeworkDto dto, TeachingService s, CancellationToken ct) =>
            Http(await s.UpdateHomeworkAsync(id, dto, ct)));
        teach.MapPost("/homework/{id:guid}/delete", async (Guid id, TeachingService s, CancellationToken ct) =>
            Http(await s.DeleteHomeworkAsync(id, ct)));
        teach.MapPost("/homework/{id:guid}/attachments", UploadAttachment)
            // Protected by the X-Requested-With CSRF header check instead (see Program.cs). Kestrel's 30 MB body
            // limit stops huge uploads early; the 10 MB file limit is enforced below.
            .DisableAntiforgery();
        teach.MapPost("/topics/{id:guid}/resources", UploadTopicResource).DisableAntiforgery();
        teach.MapPost("/homework/{id:guid}/completion", async (Guid id, MarkCompletionDto dto, ClassroomService s, CancellationToken ct) =>
            Http(await s.MarkCompletionAsync(id, dto.Marks ?? [], ct)));
        teach.MapPost("/classes/{id:guid}/students/{studentId:guid}/progress",
            async (Guid id, Guid studentId, SaveProgressDto dto, ClassroomService s, CancellationToken ct) =>
            {
                var r = await s.AddProgressAsync(id, studentId, dto, ct);
                return r.Outcome == Outcome.Ok ? Results.Ok(new { id = r.Value, message = r.Message }) : Http(r);
            });
        teach.MapGet("/classes/{id:guid}/students/{studentId:guid}/progress",
            async (Guid id, Guid studentId, ClassroomService s, CancellationToken ct) => Http(await s.ProgressHistoryAsync(id, studentId, ct)));
        teach.MapPost("/classes/{id:guid}/announcements", async (Guid id, SaveAnnouncementDto dto, ClassroomService s, CancellationToken ct) =>
        {
            var r = await s.AnnounceAsync(id, dto.Body, ct);
            return r.Outcome == Outcome.Ok ? Results.Ok(new { id = r.Value, message = r.Message }) : Http(r);
        });
        teach.MapPost("/announcements/{id:guid}/delete", async (Guid id, ClassroomService s, CancellationToken ct) =>
            Http(await s.DeleteAnnouncementAsync(id, ct)));
        teach.MapGet("/classes/{id:guid}/assessments", async (Guid id, AssessmentService s, CancellationToken ct) => Http(await s.ListAsync(id, ct)));
        teach.MapPost("/classes/{id:guid}/assessments", async (Guid id, SaveAssessmentDto dto, AssessmentService s, CancellationToken ct) =>
        {
            var r = await s.CreateAsync(id, dto, ct);
            return r.Outcome == Outcome.Ok ? Results.Ok(new { id = r.Value, message = r.Message }) : Http(r);
        });
        teach.MapPut("/assessments/{id:guid}", async (Guid id, SaveAssessmentDto dto, AssessmentService s, CancellationToken ct) =>
            Http(await s.UpdateAsync(id, dto, ct)));
        teach.MapPost("/assessments/{id:guid}/delete", async (Guid id, AssessmentService s, CancellationToken ct) =>
            Http(await s.DeleteAsync(id, ct)));
        teach.MapPost("/assessments/{id:guid}/scores", async (Guid id, SaveScoresDto dto, AssessmentService s, CancellationToken ct) =>
            Http(await s.SaveScoresAsync(id, dto.Scores ?? [], ct)));
        teach.MapPost("/attachments/{id:guid}/delete", async (Guid id, TeachingService s, CancellationToken ct) =>
            Http(await s.DeleteAttachmentAsync(id, ct)));
        teach.MapPost("/classes/{id:guid}/curriculum", async (Guid id, AssignCurriculumDto dto, CurriculumService s, CancellationToken ct) =>
            Http(await s.AssignAsync(id, dto.CurriculumId, ct)));
        teach.MapGet("/sessions/{id:guid}/wrap-up", async (Guid id, TeachingService s, CancellationToken ct) =>
            Http(await s.GetWrapUpAsync(id, ct)));
        teach.MapPost("/sessions/{id:guid}/wrap-up", async (Guid id, SaveWrapUpDto dto, TeachingService s, CancellationToken ct) =>
        {
            var r = await s.SaveWrapUpAsync(id, dto, ct);
            return r.Outcome == Outcome.Ok ? Results.Ok(new { homeworkId = r.Value, message = r.Message }) : Http(r);
        });

        teach.MapGet("/curricula", async (CurriculumService s, CancellationToken ct) => Http(await s.ListAsync(ct)));
        teach.MapGet("/curricula/{id:guid}", async (Guid id, CurriculumService s, CancellationToken ct) => Http(await s.GetAsync(id, ct)));
        teach.MapPost("/curricula", async (SaveCurriculumDto dto, CurriculumService s, CancellationToken ct) =>
        {
            var r = await s.CreateAsync(dto, ct);
            return r.Outcome == Outcome.Ok ? Results.Ok(new { id = r.Value, message = r.Message }) : Http(r);
        });
        teach.MapPut("/curricula/{id:guid}", async (Guid id, SaveCurriculumDto dto, CurriculumService s, CancellationToken ct) =>
            Http(await s.UpdateAsync(id, dto, ct)));
        teach.MapPost("/curricula/{id:guid}/delete", async (Guid id, CurriculumService s, CancellationToken ct) =>
            Http(await s.DeleteAsync(id, ct)));

        // Shared by teachers and parents (access checked per file).
        g.MapGet("/attachments/{id:guid}", DownloadAttachment);
        g.MapGet("/classes/{id:guid}/students/{studentId:guid}/report",
            async (Guid id, Guid studentId, ReportService s, CancellationToken ct) => Http(await s.TermReportAsync(id, studentId, ct)));
        g.MapGet("/learning", async (TeachingService s, CancellationToken ct) => Results.Ok(await s.LearningAsync(ct)));
    }

    private static async Task<IResult> UploadAttachment(Guid id, IFormFile? file, TeachingService s, CancellationToken ct)
    {
        if (file is null) return Err(400, "invalid", "Choose a PDF to upload.");
        if (file.Length > TeachingService.MaxFileBytes) return Err(400, "invalid", "PDFs can be at most 10 MB.");
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var r = await s.AddAttachmentAsync(id, file.FileName, ms.ToArray(), ct);
        return r.Outcome == Outcome.Ok ? Results.Ok(r.Value) : Http(r);
    }

    private static async Task<IResult> UploadTopicResource(Guid id, IFormFile? file, TeachingService s, CancellationToken ct)
    {
        if (file is null) return Err(400, "invalid", "Choose a PDF to upload.");
        if (file.Length > TeachingService.MaxFileBytes) return Err(400, "invalid", "PDFs can be at most 10 MB.");
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var r = await s.AddTopicResourceAsync(id, file.FileName, ms.ToArray(), ct);
        return r.Outcome == Outcome.Ok ? Results.Ok(r.Value) : Http(r);
    }

    private static async Task<IResult> DownloadAttachment(Guid id, bool? download, TeachingService s, HttpContext http, CancellationToken ct)
    {
        var file = await s.DownloadAsync(id, ct);
        if (file is not { } f) return Err(404, "not_found", "File not found.");
        // Served as a PDF only: the bytes were checked on upload, nosniff stops content-type guessing,
        // and the CSP blocks the response from running script if a browser ever rendered it as a page.
        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        http.Response.Headers["Content-Security-Policy"] = "default-src 'none'; object-src 'self'";
        var cd = new ContentDispositionHeaderValue(download == true ? "attachment" : "inline");
        cd.SetHttpFileName(f.Meta.FileName);
        http.Response.Headers[HeaderNames.ContentDisposition] = cd.ToString();
        return Results.Bytes(f.Content, "application/pdf");
    }

    private static IResult Http<T>(Res<T> r) => r.Outcome == Outcome.Ok ? Results.Ok(r.Value) : Http(new Result(r.Outcome, null, r.Message));

    private static IResult Http(Result r) => r.Outcome switch
    {
        Outcome.Ok => Results.Ok(new { id = r.Id, message = r.Message }),
        Outcome.NotFound => Err(404, "not_found", r.Message ?? "Not found."),
        Outcome.Forbidden => Err(403, "forbidden", r.Message ?? "You do not have access to this."),
        Outcome.Invalid => Err(400, "invalid", r.Message ?? "Check the form and try again."),
        _ => Err(409, "conflict", r.Message ?? "Conflict."),
    };

    private static IResult Err(int status, string code, string message) => Results.Json(new { code, message }, statusCode: status);
}
