namespace EventFlow.Domain.Catalog;

/// <summary>
/// The event lifecycle (FR-EVT-15). Cancelled and Completed are final: nothing leaves them.
/// <code>
/// Draft ──publish──▶ Published ◀──publish── Unpublished
///   │                  │  └──unpublish──────────▶│
///   │                  ├──cancel──▶ Cancelled ◀──┤
///   └──cancel─────────▶│                         │
///                      └──complete─▶ Completed ◀─┘
/// </code>
/// </summary>
public static class EventStatusRules
{
    private static readonly Dictionary<EventStatus, EventStatus[]> Allowed = new()
    {
        [EventStatus.Draft] = [EventStatus.Published, EventStatus.Cancelled],
        [EventStatus.Published] = [EventStatus.Unpublished, EventStatus.Cancelled, EventStatus.Completed],
        [EventStatus.Unpublished] = [EventStatus.Published, EventStatus.Cancelled, EventStatus.Completed],
        [EventStatus.Cancelled] = [],
        [EventStatus.Completed] = [],
    };

    public static bool CanMove(EventStatus from, EventStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static IReadOnlyList<EventStatus> NextStatuses(EventStatus from) =>
        Allowed.TryGetValue(from, out var targets) ? targets : [];

    public static bool IsFinal(EventStatus status) => NextStatuses(status).Count == 0;
}
