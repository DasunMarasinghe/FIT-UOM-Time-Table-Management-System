using Timetable.Api.Common.Paging;

namespace Timetable.Api.Services.Academic;

/// <summary>The common shape of the academic-data CRUD services, used by CrudController.</summary>
public interface ICrudService<TDto, in TRequest, in TQuery> where TQuery : PageQuery
{
    Task<PagedResult<TDto>> ListAsync(TQuery query, CancellationToken ct);
    Task<TDto> GetAsync(Guid id, CancellationToken ct);
    Task<TDto> CreateAsync(TRequest request, CancellationToken ct);
    Task<TDto> UpdateAsync(Guid id, TRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}
