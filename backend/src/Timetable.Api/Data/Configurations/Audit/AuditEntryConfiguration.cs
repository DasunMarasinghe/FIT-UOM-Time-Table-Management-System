using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Data.Conventions;
using Timetable.Api.Domain.Audit;

namespace Timetable.Api.Data.Configurations.Audit;

public class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public const int EntityNameLength = 300;
    public const int ActorNameLength = 150;

    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        // Not a BaseEntity, so the snake_case names are set here.
        b.ToTable("audit_entries");
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        b.Property(x => x.ActorUserId).HasColumnName("actor_user_id").HasMaxLength(450).IsRequired();
        b.Property(x => x.ActorName).HasColumnName("actor_name").HasMaxLength(ActorNameLength).IsRequired();
        b.Property(x => x.Action).HasColumnName("action").HasMaxLength(32)
            .HasConversion(new UpperSnakeEnumConverter<AuditAction>());
        b.Property(x => x.EntityType).HasColumnName("entity_type").HasMaxLength(64).IsRequired();
        b.Property(x => x.EntityId).HasColumnName("entity_id").HasMaxLength(900).IsRequired();
        b.Property(x => x.EntityName).HasColumnName("entity_name").HasMaxLength(EntityNameLength).IsRequired();
        b.Property(x => x.Changes).HasColumnName("changes").IsRequired();

        b.HasIndex(x => x.OccurredAt);
        b.HasIndex(x => x.EntityType);
    }
}
