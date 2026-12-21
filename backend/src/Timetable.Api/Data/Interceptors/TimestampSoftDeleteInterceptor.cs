using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;

namespace Timetable.Api.Data.Interceptors;

/// <summary>
/// Sets created_at / updated_at, and turns every delete of a BaseEntity into a soft delete (sets deleted_at).
/// Rows with deleted_at set are hidden by the global query filter in ApplicationDbContext.
/// Kept separate from the audit interceptor (Member 1).
/// </summary>
public sealed class TimestampSoftDeleteInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Apply(DbContext? context)
    {
        if (context is null) return;

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in context.ChangeTracker.Entries<BaseEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;

                case EntityState.Modified:
                    entry.Property(e => e.CreatedAt).IsModified = false;
                    entry.Entity.UpdatedAt = now;
                    break;

                case EntityState.Deleted:
                    // Soft delete: keep the row, only stamp deleted_at.
                    entry.State = EntityState.Unchanged;
                    entry.Entity.DeletedAt = now;
                    entry.Entity.UpdatedAt = now;
                    entry.Property(e => e.DeletedAt).IsModified = true;
                    entry.Property(e => e.UpdatedAt).IsModified = true;
                    break;
            }
        }
    }
}
