namespace Timetable.Api.Domain.Halls;

// Stored in the database and sent in JSON as UPPER_SNAKE strings (LECTURE_HALL, NEEDS_REPAIR).

public enum HallType { LectureHall, ComputerLab }

/// <summary>Only WORKING equipment counts when a class needs it.</summary>
public enum EquipmentCondition { Working, NeedsRepair, OutOfOrder }

/// <summary>MAIN teaches the subject; ASSISTANT helps, for example in labs.</summary>
public enum AllocationRole { Main, Assistant }
