using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Identity;
using EventFlow.Infrastructure.Identity;
using FastEndpoints;
using FluentValidation;

namespace EventFlow.Api.Features.Auth;

// Tokens arrive from links in emails: /verify-email?userId=…&token=… and
// /reset-password?userId=…&token=… on the web app, which posts them here.

public sealed class VerifyEmailRequest
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
}

public sealed class VerifyEmailRequestValidator : Validator<VerifyEmailRequest>
{
    public VerifyEmailRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2048);
    }
}

public sealed class VerifyEmailEndpoint : Endpoint<VerifyEmailRequest>
{
    private readonly IIdentityService _identity;

    public VerifyEmailEndpoint(IIdentityService identity) => _identity = identity;

    public override void Configure()
    {
        Post("/auth/verify-email");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.AccountToken));
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Auth").Produces(StatusCodes.Status204NoContent).ProducesProblemDetails());
        Summary(s =>
        {
            s.Summary = "Confirm an email address.";
            s.Description =
                "Uses the userId and token from the verification email link. Confirming twice succeeds. " +
                "400 INVALID_OR_EXPIRED_TOKEN if the link is wrong or older than 24 hours.";
        });
    }

    public override async Task HandleAsync(VerifyEmailRequest req, CancellationToken ct)
    {
        await _identity.ConfirmEmailAsync(req.UserId, req.Token, ct);
        await Send.NoContentAsync(ct);
    }
}

public sealed class EmailOnlyRequest
{
    public string Email { get; set; } = string.Empty;
}

public sealed class EmailOnlyRequestValidator : Validator<EmailOnlyRequest>
{
    public EmailOnlyRequestValidator() => RuleFor(x => x.Email).NotEmpty().MaximumLength(256).EmailAddress();
}

/// <summary>Accepted response for requests that never reveal whether the account exists.</summary>
public sealed record AcceptedResponse(string Message);

public sealed class ResendVerificationEndpoint : Endpoint<EmailOnlyRequest, AcceptedResponse>
{
    private readonly IIdentityService _identity;

    public ResendVerificationEndpoint(IIdentityService identity) => _identity = identity;

    public override void Configure()
    {
        Post("/auth/resend-verification");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.AccountEmail));
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Auth").Produces<AcceptedResponse>(StatusCodes.Status202Accepted));
        Summary(s =>
        {
            s.Summary = "Send a new verification email.";
            s.Description = "Always returns 202. An email is sent only if the account exists and is not yet confirmed.";
        });
    }

    public override async Task HandleAsync(EmailOnlyRequest req, CancellationToken ct)
    {
        await _identity.ResendEmailConfirmationAsync(req.Email, ct);
        await Send.ResponseAsync(
            new AcceptedResponse("If that account needs confirming, we have sent a new link. Check your inbox."),
            StatusCodes.Status202Accepted,
            ct);
    }
}

public sealed class ForgotPasswordEndpoint : Endpoint<EmailOnlyRequest, AcceptedResponse>
{
    private readonly IIdentityService _identity;

    public ForgotPasswordEndpoint(IIdentityService identity) => _identity = identity;

    public override void Configure()
    {
        Post("/auth/forgot-password");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.AccountEmail));
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Auth").Produces<AcceptedResponse>(StatusCodes.Status202Accepted));
        Summary(s =>
        {
            s.Summary = "Request a password-reset link.";
            s.Description =
                "Always returns 202 with the same message, whether or not the email has an account, so this endpoint " +
                "cannot be used to find accounts. The link is valid for 1 hour and works once.";
        });
    }

    public override async Task HandleAsync(EmailOnlyRequest req, CancellationToken ct)
    {
        await _identity.RequestPasswordResetAsync(req.Email, ct);
        await Send.ResponseAsync(
            new AcceptedResponse("If an account exists for that email, we have sent a password reset link."),
            StatusCodes.Status202Accepted,
            ct);
    }
}

public sealed class ResetPasswordRequest
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequestValidator : Validator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.NewPassword).NotEmpty().MaximumLength(IdentityPolicy.PasswordMaxLength);
    }
}

public sealed class ResetPasswordEndpoint : Endpoint<ResetPasswordRequest>
{
    private readonly IIdentityService _identity;

    public ResetPasswordEndpoint(IIdentityService identity) => _identity = identity;

    public override void Configure()
    {
        Post("/auth/reset-password");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.AccountToken));
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Auth").Produces(StatusCodes.Status204NoContent).ProducesProblemDetails());
        Summary(s =>
        {
            s.Summary = "Set a new password with a reset link.";
            s.Description =
                "Uses the userId and token from the reset email. On success every session is signed out. " +
                "400 INVALID_OR_EXPIRED_TOKEN if the link was already used or expired; 400 VALIDATION_FAILED with " +
                "errors.newPassword if the password does not meet the policy.";
        });
    }

    public override async Task HandleAsync(ResetPasswordRequest req, CancellationToken ct)
    {
        await _identity.ResetPasswordAsync(req.UserId, req.Token, req.NewPassword, ct);
        await Send.NoContentAsync(ct);
    }
}
