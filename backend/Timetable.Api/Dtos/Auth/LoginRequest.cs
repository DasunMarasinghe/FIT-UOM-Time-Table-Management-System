using System.ComponentModel.DataAnnotations;

namespace Timetable.Api.Dtos.Auth;

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);
