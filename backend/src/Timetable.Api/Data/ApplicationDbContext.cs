using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Timetable.Api.Data.Conventions;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Audit;
using Timetable.Api.Domain.Calendar;
using Timetable.Api.Domain.Changes;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Domain.Requests;
using Timetable.Api.Domain.Timetable;

namespace Timetable.Api.Data;

/// <summary>
/// The shared DbContext (owned by Member 2; Member 2 reviews every migration).
///
/// Conventions applied to every entity that derives from BaseEntity (all module tables):
///  - snake_case table and column names (C# DegreeProgrammeId -> degree_programme_id)
///  - UUID primary key, created_at, updated_at
///  - soft delete through deleted_at, hidden by a global query filter
///    (call IgnoreQueryFilters() to see deleted rows)
///  - enums stored as UPPER_SNAKE text
/// The ASP.NET Identity tables (AspNet*) keep their default names and are not affected.
///
/// To add your module's tables: add DbSets here, put an IEntityTypeConfiguration per entity
/// under Data/Configurations/&lt;Module&gt;/, then pull main and run dotnet ef migrations add.
/// </summary>
public class ApplicationDbContext
    : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    // Member 1: who changed what
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    // Member 2: academic data
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<DegreeProgramme> DegreeProgrammes => Set<DegreeProgramme>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Semester> Semesters => Set<Semester>();
    public DbSet<AcademicCalendarEvent> AcademicCalendarEvents => Set<AcademicCalendarEvent>();
    public DbSet<Lecturer> Lecturers => Set<Lecturer>();
    public DbSet<Offering> Offerings => Set<Offering>();

    // Member 2: CA exams
    public DbSet<ExamBooking> ExamBookings => Set<ExamBooking>();
    public DbSet<ExamRoom> ExamRooms => Set<ExamRoom>();

    // Member 5: notifications
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ClassRequest> ClassRequests => Set<ClassRequest>();
    public DbSet<ApprovalRecord> ApprovalRecords => Set<ApprovalRecord>();
    public DbSet<SessionChange> SessionChanges => Set<SessionChange>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<ClassReminder> ClassReminders => Set<ClassReminder>();

    // Member 3: timetable
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Occurrence> Occurrences => Set<Occurrence>();

    // Member 4: halls and lecturer allocation
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Hall> Halls => Set<Hall>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<HallEquipment> HallEquipment => Set<HallEquipment>();
    public DbSet<HallAvailability> HallAvailability => Set<HallAvailability>();
    public DbSet<HallMaintenance> HallMaintenance => Set<HallMaintenance>();
    public DbSet<LecturerAvailability> LecturerAvailability => Set<LecturerAvailability>();
    public DbSet<Allocation> Allocations => Set<Allocation>();

    // Reports and calendar export
    public DbSet<CalendarFeed> CalendarFeeds => Set<CalendarFeed>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Needed by the exclusion constraints on occurrences (added with Member 3's migration).
        modelBuilder.HasPostgresExtension("btree_gist");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        ApplyBaseEntityConventions(modelBuilder);
    }

    /// <summary>Enums are stored as UPPER_SNAKE text; the longest name fits easily.</summary>
    private const int EnumColumnLength = 32;

    private static void ApplyBaseEntityConventions(ModelBuilder modelBuilder)
    {
        var entityTypes = modelBuilder.Model.GetEntityTypes()
            .Where(t => typeof(BaseEntity).IsAssignableFrom(t.ClrType) && t.BaseType is null)
            .ToList();

        foreach (var entityType in entityTypes)
        {
            var clrType = entityType.ClrType;

            // Table name from the DbSet name (plural), e.g. DegreeProgrammes -> degree_programmes.
            var tableName = entityType.GetTableName() ?? clrType.Name;
            entityType.SetTableName(NameCase.ToSnakeCase(tableName));

            foreach (var property in entityType.GetProperties())
            {
                property.SetColumnName(NameCase.ToSnakeCase(property.Name));

                var enumType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (enumType.IsEnum && property.GetValueConverter() is null)
                {
                    var converter = (ValueConverter)Activator.CreateInstance(
                        typeof(UpperSnakeEnumConverter<>).MakeGenericType(enumType))!;
                    property.SetValueConverter(converter);
                    property.SetMaxLength(EnumColumnLength);
                }
            }

            var builder = modelBuilder.Entity(clrType);
            builder.Property(nameof(BaseEntity.Id)).ValueGeneratedNever();
            builder.Property(nameof(BaseEntity.CreatedAt)).HasDefaultValueSql("now()");
            builder.Property(nameof(BaseEntity.UpdatedAt)).HasDefaultValueSql("now()");

            // Soft delete: e => e.DeletedAt == null
            var parameter = Expression.Parameter(clrType, "e");
            var filter = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(parameter, nameof(BaseEntity.DeletedAt)),
                    Expression.Constant(null, typeof(DateTimeOffset?))),
                parameter);
            builder.HasQueryFilter(filter);
        }
    }
}
