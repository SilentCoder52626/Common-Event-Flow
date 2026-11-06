using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Identity;
using EventFlow.Infrastructure.Identity;
using FastEndpoints;
using FluentValidation;

namespace EventFlow.Api.Features.Auth;

public sealed class RegisterRequest
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Shape checks only. The password policy itself is enforced by ASP.NET Identity
/// (<see cref="IdentityPolicy"/>), so there is a single source of truth.
/// </summary>
public sealed class RegisterRequestValidator : Validator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(IdentityPolicy.PasswordMaxLength);
    }
}

public sealed class RegisterEndpoint : Endpoint<RegisterRequest, UserResponse>
{
    private readonly IIdentityService _identity;

    public RegisterEndpoint(IIdentityService identity) => _identity = identity;

    public override void Configure()
    {
        Post("/auth/register");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.Register));
        Version(1);
        AllowAnonymous();
        Description(b => b
            .WithTags("Auth")
            .Produces<UserResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Register a new account.";
            s.Description =
                $"Creates an account that can book and organize events. Password: at least {IdentityPolicy.PasswordMinLength} " +
                "characters with upper-case, lower-case and a digit. Returns 409 EMAIL_ALREADY_REGISTERED if the email is taken.";
        });
    }

    public override async Task HandleAsync(RegisterRequest req, CancellationToken ct)
    {
        var user = await _identity.RegisterAsync(new RegisterUserCommand(req.Name, req.Email, req.Password), ct);
        await Send.ResponseAsync(UserResponse.From(user), StatusCodes.Status201Created, ct);
    }
}
