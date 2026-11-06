using EventFlow.Infrastructure.Identity;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;

namespace EventFlow.UnitTests.Identity;

public class IdentityErrorMapperTests
{
    [Theory]
    [InlineData("PasswordTooShort", "password")]
    [InlineData("PasswordRequiresUpper", "password")]
    [InlineData("InvalidEmail", "email")]
    [InlineData("DuplicateEmail", "email")]
    [InlineData("InvalidUserName", "email")]
    [InlineData("ConcurrencyFailure", "general")]
    public void Codes_map_to_request_fields(string code, string field)
        => IdentityErrorMapper.FieldFor(code).Should().Be(field);

    [Fact]
    public void Errors_are_grouped_per_field()
    {
        var errors = IdentityErrorMapper.ToFieldErrors(
        [
            new IdentityError { Code = "PasswordTooShort", Description = "Too short." },
            new IdentityError { Code = "PasswordRequiresDigit", Description = "Needs a digit." },
            new IdentityError { Code = "InvalidEmail", Description = "Bad email." },
        ]);

        errors["password"].Should().Equal("Too short.", "Needs a digit.");
        errors["email"].Should().Equal("Bad email.");
    }

    [Fact]
    public void Duplicate_email_or_user_name_counts_as_duplicate_account()
    {
        IdentityErrorMapper.IsDuplicateAccount([new IdentityError { Code = "DuplicateUserName" }]).Should().BeTrue();
        IdentityErrorMapper.IsDuplicateAccount([new IdentityError { Code = "PasswordTooShort" }]).Should().BeFalse();
    }
}
