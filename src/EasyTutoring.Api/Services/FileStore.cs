using EasyTutoring.Core.Entities;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>
/// Where uploaded file bytes live. Callers check access first; the store only saves, reads and deletes by id.
/// Today: <see cref="DbFileStore"/> (Postgres). Later: an S3 / Azure Blob implementation with the same interface.
/// </summary>
public interface IFileStore
{
    Task SaveAsync(Guid id, byte[] content, CancellationToken ct);
    Task<byte[]?> ReadAsync(Guid id, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

/// <summary>Stores files in the attachment_blobs table: tenant-isolated by RLS and included in database backups.</summary>
public sealed class DbFileStore(AppDbContext db) : IFileStore
{
    public async Task SaveAsync(Guid id, byte[] content, CancellationToken ct)
    {
        db.AttachmentBlobs.Add(new AttachmentBlob { Id = id, Content = content });
        await db.SaveChangesAsync(ct);
    }

    public Task<byte[]?> ReadAsync(Guid id, CancellationToken ct)
        => db.AttachmentBlobs.AsNoTracking().Where(b => b.Id == id).Select(b => b.Content).FirstOrDefaultAsync(ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct)
        => await db.AttachmentBlobs.Where(b => b.Id == id).ExecuteDeleteAsync(ct);
}
