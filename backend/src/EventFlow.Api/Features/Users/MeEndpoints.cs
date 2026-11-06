using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using FastEndpoints;
using FluentValidation;

namespace EventFlow.Api.Features.Users;

public sealed record ProfileResponse(
    Guid Id,
    string Email,
    bool EmailConfirmed,
    string Name,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc)
{
    public static ProfileResponse From(UserProfile p) =>
        new(p.Id, p.Email, p.EmailConfirmed, p.Name, p.PhoneNumber, p.Roles, p.CreatedAtUtc);
}

public sealed class GetMeEndpoint : EndpointWithoutRequest<ProfileResponse>
{
    private readonly IUserProfileService _profiles;
    private readonly ICurrentUser _currentUser;

    public GetMeEndpoint(IUserProfileService profiles, ICurrentUser currentUser)
    {
        _profiles = profiles;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/users/me");
        Version(1);
        Description(b => b.WithTags("Users").ProducesProblemDetails(StatusCodes.Status401Unauthorized));
        Summary(s =>
        {
            s.Summary = "Get my profile.";
            s.Description = "Read fresh from the database, so it reflects changes made since the access token was issued.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var profile = await _profiles.GetAsync(_currentUser.RequireUserId(), ct);
        await Send.OkAsync(ProfileResponse.From(profile), ct);
    }
}

public sealed class UpdateMeRequest
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Optional. Empty or null removes it.</summary>
    public string? PhoneNumber { get; set; }
}

public sealed class UpdateMeRequestValidator : Validator<UpdateMeRequest>
{
    public UpdateMeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PhoneNumber)
            .Cascade(CascadeMode.Stop) // one clear message per field
            .MaximumLength(20)
            .Matches(@"^\+?[0-9(][0-9 ()-]{5,18}[0-9]$")
            .When(x => !string.IsNullOrWhiteSpace(x.PhoneNumber))
            .WithMessage("Enter a phone number with digits, optionally starting with + and a country code.");
    }
}

public sealed class UpdateMeEndpoint : Endpoint<UpdateMeRequest, ProfileResponse>
{
    private readonly IUserProfileService _profiles;
    private readonly ICurrentUser _currentUser;

    public UpdateMeEndpoint(IUserProfileService profiles, ICurrentUser currentUser)
    {
        _profiles = profiles;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/users/me");
        Version(1);
        Description(b => b.WithTags("Users").ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Update my profile.";
            s.Description =
                "Changes name and phone number. Email and roles cannot be changed here; unknown fields are ignored. " +
                "A new name appears in access tokens after the next refresh.";
        });
    }

    public override async Task HandleAsync(UpdateMeRequest req, CancellationToken ct)
    {
        var profile = await _profiles.UpdateAsync(
            _currentUser.RequireUserId(), new UpdateProfileCommand(req.Name, req.PhoneNumber), ct);
        await Send.OkAsync(ProfileResponse.From(profile), ct);
    }
}
