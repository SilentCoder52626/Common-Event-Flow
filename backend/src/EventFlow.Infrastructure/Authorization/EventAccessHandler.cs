using EventFlow.Application.Catalog;
using EventFlow.Infrastructure.Identity.Tokens;
using Microsoft.AspNetCore.Authorization;

namespace EventFlow.Infrastructure.Authorization;

/// <summary>An operation the caller wants to perform on an event.</summary>
public sealed record EventAccessRequirement(EventOperation Operation) : IAuthorizationRequirement;

/// <summary>
/// What the handler needs to decide: who owns the event. Staff grants will be added here when
/// event staff arrive, so the decision stays in one place.
/// </summary>
public sealed record EventAccessResource(Guid EventId, Guid OwnerUserId);

/// <summary>
/// Decides event access from the caller's identity and the event's ownership, never from anything
/// the client claims about the event (PRD §4.6).
/// </summary>
public sealed class EventAccessHandler : AuthorizationHandler<EventAccessRequirement, EventAccessResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, EventAccessRequirement requirement, EventAccessResource resource)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && Guid.TryParse(context.User.FindFirst(JwtClaims.Subject)?.Value, out var userId)
            && userId == resource.OwnerUserId)
        {
            context.Succeed(requirement); // owners may perform every operation on their event
        }

        return Task.CompletedTask;
    }
}
