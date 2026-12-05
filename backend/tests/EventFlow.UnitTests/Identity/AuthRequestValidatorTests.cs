using EventFlow.Api.Features.Auth;
using FluentAssertions;

namespace EventFlow.UnitTests.Identity;

public class AuthRequestValidatorTests
{
    [Fact]
    public void Valid_registration_passes()
        => new RegisterRequestValidator()
            .Validate(new RegisterRequest { Name = "Asha", Email = "asha@example.com", Password = "x" })
            .IsValid.Should().BeTrue("the password policy itself is enforced by Identity");

    [Fact]
    public void Registration_requires_name_email_and_password()
    {
        var result = new RegisterRequestValidator().Validate(new RegisterRequest());

        // Case-insensitive: once the API has started in this process, FastEndpoints names fields as JSON does (camelCase).
        result.Errors.Select(e => e.PropertyName.ToLowerInvariant()).Distinct()
            .Should().BeEquivalentTo(nameof(RegisterRequest.Name).ToLowerInvariant(), nameof(RegisterRequest.Email).ToLowerInvariant(), nameof(RegisterRequest.Password).ToLowerInvariant());
    }

    [Fact]
    public void Registration_rejects_malformed_email_and_oversized_values()
    {
        var result = new RegisterRequestValidator().Validate(new RegisterRequest
        {
            Name = new string('n', 201),
            Email = "not-an-email",
            Password = new string('p', 129),
        });

        // Case-insensitive: once the API has started in this process, FastEndpoints names fields as JSON does (camelCase).
        result.Errors.Select(e => e.PropertyName.ToLowerInvariant()).Distinct()
            .Should().BeEquivalentTo(nameof(RegisterRequest.Name).ToLowerInvariant(), nameof(RegisterRequest.Email).ToLowerInvariant(), nameof(RegisterRequest.Password).ToLowerInvariant());
    }

    [Fact]
    public void Login_requires_email_and_password()
    {
        var result = new LoginRequestValidator().Validate(new LoginRequest());

        // Case-insensitive: once the API has started in this process, FastEndpoints names fields as JSON does (camelCase).
        result.Errors.Select(e => e.PropertyName.ToLowerInvariant()).Distinct()
            .Should().BeEquivalentTo(nameof(LoginRequest.Email).ToLowerInvariant(), nameof(LoginRequest.Password).ToLowerInvariant());
    }
}
