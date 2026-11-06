using EventFlow.Application.Common;

namespace EventFlow.UnitTests.TestDoubles;

public sealed class TestCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public Guid? SessionId { get; set; }
}
