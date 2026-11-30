using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Services.Academic;

namespace Timetable.Api.Controllers.Academic;

// Academic data endpoints (Member 2). All under /api/v1, CRUD from CrudController:
//   GET /x?page=&pageSize=&search=&<filters>, GET /x/{id}, POST /x, PUT /x/{id}, DELETE /x/{id}

[Route("api/v1/departments")]
public class DepartmentsController(DepartmentService service)
    : CrudController<DepartmentDto, DepartmentRequest, PageQuery>(service);

[Route("api/v1/programmes")]
public class ProgrammesController(DegreeProgrammeService service)
    : CrudController<DegreeProgrammeDto, DegreeProgrammeRequest, DegreeProgrammeQuery>(service);

[Route("api/v1/batches")]
public class BatchesController(BatchService service)
    : CrudController<BatchDto, BatchRequest, BatchQuery>(service);

[Route("api/v1/subjects")]
public class SubjectsController(SubjectService service)
    : CrudController<SubjectDto, SubjectRequest, SubjectQuery>(service);

[Route("api/v1/semesters")]
public class SemestersController(SemesterService service)
    : CrudController<SemesterDto, SemesterRequest, SemesterQuery>(service);

[Route("api/v1/calendar-events")]
public class CalendarEventsController(CalendarEventService service)
    : CrudController<CalendarEventDto, CalendarEventRequest, CalendarEventQuery>(service);

[Route("api/v1/lecturers")]
public class LecturersController(LecturerService service)
    : CrudController<LecturerDto, LecturerRequest, LecturerQuery>(service);

[Route("api/v1/offerings")]
public class OfferingsController(OfferingService service)
    : CrudController<OfferingDto, OfferingRequest, OfferingQuery>(service);
