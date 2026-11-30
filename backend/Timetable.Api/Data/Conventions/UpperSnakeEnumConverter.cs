using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Timetable.Api.Data.Conventions;

/// <summary>Stores enums as UPPER_SNAKE text: SemesterStatus.Draft -> "DRAFT", CalendarEventType.ExamWeek -> "EXAM_WEEK".</summary>
public sealed class UpperSnakeEnumConverter<TEnum>()
    : ValueConverter<TEnum, string>(v => EnumNames<TEnum>.ToDb(v), v => EnumNames<TEnum>.FromDb(v))
    where TEnum : struct, Enum;

public static class EnumNames<TEnum> where TEnum : struct, Enum
{
    private static readonly Dictionary<TEnum, string> ToName =
        Enum.GetValues<TEnum>().ToDictionary(v => v, v => NameCase.ToSnakeCase(v.ToString()).ToUpperInvariant());

    private static readonly Dictionary<string, TEnum> FromName =
        ToName.ToDictionary(p => p.Value, p => p.Key);

    public static string ToDb(TEnum value) => ToName[value];

    public static TEnum FromDb(string value) => FromName[value];
}
