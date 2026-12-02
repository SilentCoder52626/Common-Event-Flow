using System.Reflection;
using System.Security.Claims;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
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

    /// <summary>
    /// Every service that acts on a specific event, built with the spy guard. Add new event services
    /// here; their event-id methods are then checked automatically.
    /// </summary>
    private object CreateWithSpyGuard(Type service) => service == typeof(IOrganizerEventService)
        ? new OrganizerEventService(_host.Get<AppDbContext>(), new SpyGuard(), _host.Get<IAuditTrail>(), TimeProvider.System, _host.Get<EventFlow.Infrastructure.Notifications.BookingNotifications>(), NullLogger<OrganizerEventService>.Instance)
        : service == typeof(EventFlow.Application.Media.IEventMediaService)
            ? new EventFlow.Infrastructure.Media.EventMediaService(
                _host.Get<AppDbContext>(), new SpyGuard(), new InMemoryFileStorage(),
                NullLogger<EventFlow.Infrastructure.Media.EventMediaService>.Instance)
            : service == typeof(IEventPolicyService)
                ? new EventPolicyService(_host.Get<AppDbContext>(), new SpyGuard(), _host.Get<IAuditTrail>(), NullLogger<EventPolicyService>.Instance)
                : service == typeof(EventFlow.Application.Inventory.ITicketTypeService)
                    ? new EventFlow.Infrastructure.Inventory.TicketTypeService(
                        _host.Get<AppDbContext>(), new SpyGuard(), _host.Get<IAuditTrail>(),
                        Microsoft.Extensions.Options.Options.Create(new EventFlow.Application.Inventory.CurrencyOptions()),
                        NullLogger<EventFlow.Infrastructure.Inventory.TicketTypeService>.Instance)
                    : service == typeof(EventFlow.Application.Inventory.ISlotService)
                        ? new EventFlow.Infrastructure.Inventory.SlotService(
                            _host.Get<AppDbContext>(), new SpyGuard(), _host.Get<IAuditTrail>(),
                            Microsoft.Extensions.Options.Options.Create(new EventFlow.Application.Inventory.CurrencyOptions()),
                            TimeProvider.System, NullLogger<EventFlow.Infrastructure.Inventory.SlotService>.Instance)
                        : service == typeof(IAttendeeFormService)
                            ? new AttendeeFormService(_host.Get<AppDbContext>(), new SpyGuard(), _host.Get<IAuditTrail>(), NullLogger<AttendeeFormService>.Instance)
                            : service == typeof(EventFlow.Application.Ticketing.ICheckInService)
                                ? new EventFlow.Infrastructure.Ticketing.CheckInService(
                                    _host.Get<AppDbContext>(), new SpyGuard(), new FakeInventoryCounterStore(_host.Get<AppDbContext>()),
                                    _host.Get<IAuditTrail>(), TimeProvider.System, NullLogger<EventFlow.Infrastructure.Ticketing.CheckInService>.Instance)
                                : service == typeof(EventFlow.Application.Payments.IRefundManagementService)
                                    ? new EventFlow.Infrastructure.Payments.RefundManagementService(
                                        _host.Get<AppDbContext>(), new NoRefunds(), new SpyGuard(), _host.Get<IAuditTrail>(), TimeProvider.System,
                                        NullLogger<EventFlow.Infrastructure.Payments.RefundManagementService>.Instance)
                                    : service == typeof(EventFlow.Application.Bookings.IBookingCancellationService)
                                        ? new EventFlow.Infrastructure.Bookings.BookingCancellationService(
                                            _host.Get<AppDbContext>(), null!, null!, new FakeInventoryCounterStore(_host.Get<AppDbContext>()), new NoRefunds(),
                                            new SpyGuard(), _host.Get<IAuditTrail>(), TimeProvider.System, TestTickets.Issuer(_host.Get<AppDbContext>()),
                                            TestNotifications.For(_host), NullLogger<EventFlow.Infrastructure.Bookings.BookingCancellationService>.Instance)
                                        : service == typeof(EventFlow.Application.Bookings.IEventCancellationProcessor)
                                            ? new EventFlow.Infrastructure.Bookings.EventCancellationProcessor(
                                                _host.Get<AppDbContext>(), null!, new SpyGuard(),
                                                NullLogger<EventFlow.Infrastructure.Bookings.EventCancellationProcessor>.Instance)
                                            : service == typeof(EventFlow.Application.Reporting.IEventReportService)
                                                ? new EventFlow.Infrastructure.Reporting.EventReportService(_host.Get<AppDbContext>(), new SpyGuard(), TimeProvider.System)
                                                : service == typeof(EventFlow.Application.Reporting.IAttendeeReportService)
                                                    ? new EventFlow.Infrastructure.Reporting.AttendeeReportService(_host.Get<AppDbContext>(), new SpyGuard(),
                                                        _host.Get<IAuditTrail>(), TimeProvider.System, NullLogger<EventFlow.Infrastructure.Reporting.AttendeeReportService>.Instance)
                                                    : throw new InvalidOperationException($"Add a factory for {service.Name}.");

    private static readonly Type[] EventServices =
        [typeof(IOrganizerEventService), typeof(EventFlow.Application.Media.IEventMediaService), typeof(IEventPolicyService),
         typeof(EventFlow.Application.Inventory.ITicketTypeService), typeof(EventFlow.Application.Inventory.ISlotService),
         typeof(IAttendeeFormService), typeof(EventFlow.Application.Ticketing.ICheckInService),
         typeof(EventFlow.Application.Payments.IRefundManagementService), typeof(EventFlow.Application.Bookings.IBookingCancellationService),
         typeof(EventFlow.Application.Bookings.IEventCancellationProcessor), typeof(EventFlow.Application.Reporting.IEventReportService),
         typeof(EventFlow.Application.Reporting.IAttendeeReportService)];

    /// <summary>Never reached: the guard throws first.</summary>
    private sealed class NoRefunds : EventFlow.Application.Payments.IRefundService
    {
        public Task<EventFlow.Domain.Payments.RefundStatus> SendAsync(Guid refundId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> ProgressInFlightAsync(int batchSize, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    public static TheoryData<string, string> EventSpecificMethods()
    {
        var data = new TheoryData<string, string>();
        foreach (var service in EventServices)
        {
            foreach (var method in service.GetMethods().Where(m => m.GetParameters().Any(p => p.Name == "eventId")))
            {
                data.Add(service.Name, method.Name);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(EventSpecificMethods))]
    public async Task Every_method_taking_an_event_id_checks_access_before_anything_else(string serviceName, string methodName)
    {
        var serviceType = EventServices.Single(t => t.Name == serviceName);
        var service = CreateWithSpyGuard(serviceType);
        var method = serviceType.GetMethod(methodName)!;
        var args = method.GetParameters().Select(DefaultFor).ToArray();

        var act = async () => await (Task)method.Invoke(service, args)!;

        await act.Should().ThrowAsync<GuardCalled>($"{serviceName}.{methodName} must call IEventAccessGuard before doing anything else");
    }

    [Fact]
    public void The_convention_test_actually_covers_methods()
        => EventSpecificMethods().Count.Should().BeGreaterThanOrEqualTo(32);

    private static object? DefaultFor(ParameterInfo p) =>
        p.ParameterType == typeof(Guid) ? Guid.NewGuid()
        : p.ParameterType == typeof(CancellationToken) ? CancellationToken.None
        : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
        : null;
}
