using Timetable.Api.Services.Halls;
using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Application.Timetable.Generation;

namespace Timetable.Api.Services.Timetable;

public static class TimetableModule
{
    /// <summary>Registers the timetable module (Member 3).</summary>
    public static IServiceCollection AddTimetableModule(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<OccurrenceGenerator>();
        services.AddScoped<IClashService, ClashService>();
        services.AddScoped<IOccurrenceReader, EfOccurrenceReader>();
        services.AddScoped<SessionService>();
        services.AddScoped<FreeSlotFinder>();
        services.AddScoped<FreeSlotService>();
        services.AddScoped<UnallocatedService>();

        // TEMPORARY until Member 2's calendar engine and Member 4's workload engine.
        // Those members replace these lines with their own implementations.
        services.AddScoped<IAcademicCalendar, EfAcademicCalendar>();
        services.AddScoped<IWorkloadReader, EfWorkloadReader>();

        // Member 4: real hall and lecturer data for the clash checker.
        services.AddScoped<IResourceFacts, HallResourceFacts>();

        return services;
    }
}
