using Timetable.Api.Common.Errors;

namespace Timetable.Api.Services.Academic;

/// <summary>
/// Integrity rule: a record that other records still depend on cannot be deleted.
/// Builds a message such as "IN2101 has 2 offerings." and throws 409 IN_USE.
/// </summary>
public static class DeleteGuard
{
    public static void ThrowIfInUse(string label, params (int Count, string Singular, string Plural)[] dependents)
    {
        var parts = dependents
            .Where(d => d.Count > 0)
            .Select(d => $"{d.Count} {(d.Count == 1 ? d.Singular : d.Plural)}")
            .ToList();

        if (parts.Count == 0) return;

        var list = parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1];
        throw new InUseException($"{label} has {list}. Remove or move them first.");
    }
}
