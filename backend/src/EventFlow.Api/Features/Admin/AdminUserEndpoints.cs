using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Identity;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

public sealed record AdminUserResponse(
    Guid Id, string Name, string Email, bool EmailConfirmed, UserStatus Status, string Role, DateTimeOffset CreatedAtUtc)
{
    public static AdminUserResponse From(AdminUserRow u) => new(u.Id, u.Name, u.Email, u.EmailConfirmed, u.Status, u.Role, u.CreatedAtUtc);
}

public sealed record AdminActionResponse(string Action, string? Reason, DateTimeOffset AtUtc, Guid? ByUserId, string? ByName, string? Role);

public sealed record AdminUserDetailResponse(
    AdminUserResponse User,
    int EventsOrganized,
    int Bookings,
    int ActiveSessions,
    DateTimeOffset? LastActiveAtUtc,
    IReadOnlyList<AdminActionResponse> StatusHistory)
{
    public static AdminUserDetailResponse From(AdminUserDetail d) => new(
        AdminUserResponse.From(d.User), d.EventsOrganized, d.Bookings, d.ActiveSessions, d.LastActiveAtUtc,
        d.StatusHistory.Select(h => new AdminActionResponse(h.Action, h.Reason, h.AtUtc, h.ByUserId, h.ByName, h.Role)).ToList());
}

public sealed class ListAdminUsersRequest
{
    /// <summary>Part of a name or email address.</summary>
    public string? Search { get; set; }

    public UserStatus? Status { get; set; }

    /// <summary>User, Admin or SuperAdmin.</summary>
    public string? Role { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>Find accounts (FR-ADM-01).</summary>
public sealed class ListAdminUsersEndpoint : Endpoint<ListAdminUsersRequest, PageResponse<AdminUserResponse>>
{
    private readonly IAdminUserService _users;

    public ListAdminUsersEndpoint(IAdminUserService users) => _users = users;

    public override void Configure()
    {
        Get("/admin/users");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Search accounts.";
            s.Description = $"search: part of a name or email. status: Active, Suspended or Deactivated. role: User, Admin or SuperAdmin. Newest first; page, pageSize (max {PageRequest.MaxPageSize}).";
        });
    }

    public override async Task HandleAsync(ListAdminUsersRequest req, CancellationToken ct)
    {
        var page = await _users.SearchAsync(new AdminUserQuery(req.Search, req.Status, req.Role), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, AdminUserResponse.From), ct);
    }
}

public sealed class AdminUserRequest
{
    public Guid UserId { get; set; }
}

public sealed class GetAdminUserEndpoint : Endpoint<AdminUserRequest, AdminUserDetailResponse>
{
    private readonly IAdminUserService _users;

    public GetAdminUserEndpoint(IAdminUserService users) => _users = users;

    public override void Configure()
    {
        Get("/admin/users/{userId:guid}");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "One account, with its activity and status history.";
            s.Description = "Counts of events organized, bookings and active sessions; suspensions and reinstatements with their reasons, newest first.";
        });
    }

    public override async Task HandleAsync(AdminUserRequest req, CancellationToken ct) =>
        await Send.OkAsync(AdminUserDetailResponse.From(await _users.GetAsync(req.UserId, ct)), ct);
}

public sealed class SetUserStatusRequest
{
    public Guid UserId { get; set; }

    /// <summary>Suspended or Active.</summary>
    public UserStatus Status { get; set; }

    public string? Reason { get; set; }
}

public sealed class SetUserStatusEndpoint : Endpoint<SetUserStatusRequest, AdminUserDetailResponse>
{
    private readonly IAdminUserService _users;
    private readonly ICurrentUser _currentUser;

    public SetUserStatusEndpoint(IAdminUserService users, ICurrentUser currentUser)
    {
        _users = users;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Patch("/admin/users/{userId:guid}/status");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Suspend or reinstate an account.";
            s.Description =
                "status: Suspended or Active; reason (10-500 characters) is required and audited. Suspending signs the person out " +
                "everywhere and stops them signing in, refreshing or booking. 409 for your own account, an administrator, a " +
                "deactivated account, or no change.";
        });
    }

    public override async Task HandleAsync(SetUserStatusRequest req, CancellationToken ct) =>
        await Send.OkAsync(AdminUserDetailResponse.From(
            await _users.SetStatusAsync(_currentUser.RequireUserId(), req.UserId, req.Status, req.Reason, ct)), ct);
}

public sealed class SetUserRoleRequest
{
    public Guid UserId { get; set; }

    /// <summary>User or Admin.</summary>
    public string? Role { get; set; }

    public string? Reason { get; set; }
}

/// <summary>Super administrators decide who the administrators are.</summary>
public sealed class SetUserRoleEndpoint : Endpoint<SetUserRoleRequest, AdminUserDetailResponse>
{
    private readonly IAdminUserService _users;
    private readonly ICurrentUser _currentUser;

    public SetUserRoleEndpoint(IAdminUserService users, ICurrentUser currentUser)
    {
        _users = users;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/admin/users/{userId:guid}/role");
        Version(1);
        Policies(AuthorizationPolicies.SuperAdmin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Make an account a regular user or an administrator (super administrators only).";
            s.Description =
                "role: User or Admin; reason (10-500 characters) is required and audited. Takes effect on the account's next " +
                "request: admin access is checked against the database, not the token. 409 for your own account, a super " +
                "administrator, a closed account, a suspended account being made an administrator, or no change.";
        });
    }

    public override async Task HandleAsync(SetUserRoleRequest req, CancellationToken ct) =>
        await Send.OkAsync(AdminUserDetailResponse.From(
            await _users.SetRoleAsync(_currentUser.RequireUserId(), req.UserId, req.Role ?? string.Empty, req.Reason, ct)), ct);
}
