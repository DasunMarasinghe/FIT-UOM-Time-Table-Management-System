using Timetable.Api.Services.Academic;
using Timetable.Api.Services.Halls;
using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Application.Timetable.Generation;
using Timetable.Application.Timetable.Problems;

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
        services.AddScoped<SessionNotifier>();
        services.AddScoped<FreeSlotFinder>();
        services.AddScoped<SlotsWithHallsFinder>();
        services.AddScoped<FreeSlotService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<UnallocatedService>();
        services.AddScoped<TimetableProblemScanner>();
        services.AddScoped<ClashFixPlanner>();
        services.AddScoped<ProblemService>();

        // Member 2's academic calendar engine (cached per semester).
        services.AddMemoryCache();
        services.AddSingleton<AcademicCalendarCache>();
        services.AddScoped<AcademicCalendar>();
        services.AddScoped<IAcademicCalendar>(sp => sp.GetRequiredService<AcademicCalendar>());

        // Member 4: real hall, lecturer and weekly-hours data for the clash checker.
        services.AddScoped<IResourceFacts, HallResourceFacts>();
        services.AddScoped<IWorkloadReader, HallWorkloadReader>();

        return services;
    }
}
