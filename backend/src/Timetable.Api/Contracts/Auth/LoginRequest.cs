using System.ComponentModel.DataAnnotations;

namespace Timetable.Api.Contracts.Auth;

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);
