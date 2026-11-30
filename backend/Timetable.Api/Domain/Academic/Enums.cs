namespace Timetable.Api.Domain.Academic;

// Stored in the database and sent in JSON as UPPER_SNAKE strings (ACTIVE, EXAM_WEEK, ODD_EVEN).

public enum ProgrammeStatus { Active, Inactive }

public enum SemesterStatus { Draft, Active, Closed }

public enum CalendarEventType { Holiday, ExamWeek, StudyWeek }

public enum WeekPattern { Weekly, OddEven }
