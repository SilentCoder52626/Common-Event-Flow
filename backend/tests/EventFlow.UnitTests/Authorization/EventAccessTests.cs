using System.Reflection;
using System.Security.Claims;
using EventFlow.Application.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Authorization;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Authorization;

public sealed class EventAccessTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    // ---- Handler -----------------------------------------------------------------------------

    private static ClaimsPrincipal User(Guid id) =>
        new(new ClaimsIdentity([new Claim("sub", id.ToString())], authenticationType: "test"));

    private static async Task<bool> AllowedAsync(ClaimsPrincipal user, Guid ownerId, EventOperation operation)
    {
        var context = new AuthorizationHandlerContext(
            [new EventAccessRequirement(operation)], user, new EventAccessResource(Guid.NewGuid(), ownerId));
        await new EventAccessHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    public static TheoryData<EventOperation> AllOperations() => new(Enum.GetValues<EventOperation>());

    [Theory]
    [MemberData(nameof(AllOperations))]
    public async Task Owners_may_perform_every_operation(EventOperation operation)
    {
        var owner = Guid.NewGuid();
        (await AllowedAsync(User(owner), owner, operation)).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(AllOperations))]
    public async Task Other_users_may_perform_no_operation(EventOperation operation)
        => (await AllowedAsync(User(Guid.NewGuid()), Guid.NewGuid(), operation)).Should().BeFalse();

    [Fact]
    public async Task Unauthenticated_identities_are_refused_even_with_the_owners_id()
    {
        var owner = Guid.NewGuid();
        var unauthenticated = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", owner.ToString())]));

        (await AllowedAsync(unauthenticated, owner, EventOperation.View)).Should().BeFalse();
    }

    // ---- Guard -------------------------------------------------------------------------------

    private async Task<(Guid Owner, Guid EventId)> SeedEventAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var created = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology), CancellationToken.None);
        return (owner, created.Id);
    }

    [Fact]
    public async Task Guard_passes_the_owner()
    {
        var (owner, eventId) = await SeedEventAsync();

        var act = () => _host.Get<IEventAccessGuard>().EnsureAsync(owner, eventId, EventOperation.Publish, CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Guard_reports_someone_elses_event_as_forbidden()
    {
        var (_, eventId) = await SeedEventAsync();

        var act = () => _host.Get<IEventAccessGuard>().EnsureAsync(Guid.NewGuid(), eventId, EventOperation.View, CancellationToken.None);

        var error = (await act.Should().ThrowAsync<DomainException>()).Which;
        error.Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        error.Type.Should().Be(ErrorType.Forbidden);
    }

    [Fact]
    public async Task Guard_reports_a_missing_event_as_not_found()
    {
        await SeedEventAsync();

        var act = () => _host.Get<IEventAccessGuard>().EnsureAsync(Guid.NewGuid(), Guid.NewGuid(), EventOperation.View, CancellationToken.None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Type.Should().Be(ErrorType.NotFound);
    }

    // ---- Convention: every event-specific organizer operation checks access first -------------

    private sealed class GuardCalled : Exception;

    private sealed class SpyGuard : IEventAccessGuard
    {
        public Task EnsureAsync(Guid userId, Guid eventId, EventOperation operation, CancellationToken cancellationToken) =>
            throw new GuardCalled();
    }

    public static TheoryData<string> EventSpecificMethods() => new(
        typeof(IOrganizerEventService).GetMethods()
            .Where(m => m.GetParameters().Any(p => p.Name == "eventId"))
            .Select(m => m.Name));

    [Theory]
    [MemberData(nameof(EventSpecificMethods))]
    public async Task Every_method_taking_an_event_id_checks_access_before_anything_else(string methodName)
    {
        var service = new OrganizerEventService(
            _host.Get<AppDbContext>(), new SpyGuard(), TimeProvider.System, NullLogger<OrganizerEventService>.Instance);
        var method = typeof(IOrganizerEventService).GetMethod(methodName)!;
        var args = method.GetParameters().Select(DefaultFor).ToArray();

        var act = async () => await (Task)method.Invoke(service, args)!;

        await act.Should().ThrowAsync<GuardCalled>($"{methodName} must call IEventAccessGuard before doing anything else");
    }

    [Fact]
    public void The_convention_test_actually_covers_methods()
        => EventSpecificMethods().Count.Should().BeGreaterThanOrEqualTo(2);

    private static object? DefaultFor(ParameterInfo p) =>
        p.ParameterType == typeof(Guid) ? Guid.NewGuid()
        : p.ParameterType == typeof(CancellationToken) ? CancellationToken.None
        : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
        : null;
}
