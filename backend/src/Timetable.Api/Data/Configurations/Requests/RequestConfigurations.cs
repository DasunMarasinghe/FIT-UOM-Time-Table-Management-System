using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Requests;

namespace Timetable.Api.Data.Configurations.Requests;

public class ClassRequestConfiguration : IEntityTypeConfiguration<ClassRequest>
{
    public void Configure(EntityTypeBuilder<ClassRequest> b)
    {
        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_class_requests_times", "end_time > start_time");
            t.HasCheckConstraint("ck_class_requests_approvals", "required_approvals >= 1 AND approvals_given >= 0");
        });

        b.Property(x => x.RequestedByUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Purpose).HasMaxLength(TextLimits.Reason).IsRequired();
        b.Property(x => x.DecisionComment).HasMaxLength(TextLimits.Reason);

        b.HasIndex(x => new { x.Status, x.Date });
        b.HasIndex(x => x.RequestedByUserId);

        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Offering).WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Lecturer).WithMany().HasForeignKey(x => x.LecturerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Hall).WithMany().HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class ApprovalRecordConfiguration : IEntityTypeConfiguration<ApprovalRecord>
{
    public void Configure(EntityTypeBuilder<ApprovalRecord> b)
    {
        b.Property(x => x.ApproverUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Comment).HasMaxLength(TextLimits.Reason);

        // Two approvers pressing "approve" at the same moment cannot both record the same step:
        // the second insert fails with a unique violation (409 DUPLICATE).
        b.HasIndex(x => new { x.ClassRequestId, x.Round, x.Step }).IsUnique();

        b.HasOne(x => x.ClassRequest).WithMany(r => r.Approvals)
            .HasForeignKey(x => x.ClassRequestId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
