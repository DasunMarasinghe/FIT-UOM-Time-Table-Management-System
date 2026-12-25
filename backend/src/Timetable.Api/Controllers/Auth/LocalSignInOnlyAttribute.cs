using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Controllers.Auth;

/// <summary>
/// For the API's own sign-in and password endpoints. When Keycloak is enabled they answer
/// 404 KEYCLOAK_SIGN_IN: Keycloak's pages do these jobs, and no password should reach the API.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LocalSignInOnlyAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var keycloak = context.HttpContext.RequestServices.GetRequiredService<IOptions<KeycloakOptions>>().Value;
        if (!keycloak.Enabled)
        {
            return;
        }

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Title = "Sign-in is handled by Keycloak",
            Detail = "Sign in, change and reset passwords on the Keycloak sign-in page.",
            Instance = context.HttpContext.Request.Path,
        };
        problem.Extensions["code"] = "KEYCLOAK_SIGN_IN";
        context.Result = new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status404NotFound,
            ContentTypes = { "application/problem+json" },
        };
    }
}
