using EventFlow.Api.Features.Users;
using FluentAssertions;

namespace EventFlow.UnitTests.Identity;

/// <remarks>Field names compare case-insensitively: once the API has started in this process, FastEndpoints names them as JSON does.</remarks>
public class UpdateMeRequestValidatorTests
{
    private readonly UpdateMeRequestValidator _validator = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("+9779801234567")]
    [InlineData("+977 980-123-4567")]
    [InlineData("(01) 4412345")]
    public void Accepts_missing_or_plausible_phone_numbers(string? phone)
        => _validator.Validate(new UpdateMeRequest { Name = "Asha", PhoneNumber = phone }).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("123")]
    [InlineData("call me maybe")]
    [InlineData("+977-980-1234567-ext-55")]
    [InlineData("<script>")]
    public void Rejects_implausible_phone_numbers(string phone)
        => _validator.Validate(new UpdateMeRequest { Name = "Asha", PhoneNumber = phone })
            .Errors.Should().ContainSingle(e => string.Equals(e.PropertyName, nameof(UpdateMeRequest.PhoneNumber), StringComparison.OrdinalIgnoreCase));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Requires_a_name(string name)
        => _validator.Validate(new UpdateMeRequest { Name = name })
            .Errors.Should().Contain(e => string.Equals(e.PropertyName, nameof(UpdateMeRequest.Name), StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Rejects_overlong_names()
        => _validator.Validate(new UpdateMeRequest { Name = new string('a', 201) }).IsValid.Should().BeFalse();
}
