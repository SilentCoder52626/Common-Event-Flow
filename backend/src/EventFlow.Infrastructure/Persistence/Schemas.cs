namespace EventFlow.Infrastructure.Persistence;

/// <summary>SQL schema per module (PRD §11.1), keeping persistence boundaries visible.</summary>
public static class Schemas
{
    public const string Identity = "identity";
    public const string Organizers = "organizers";
    public const string Catalog = "catalog";
    public const string Audit = "audit";
    public const string Inventory = "inventory";
    public const string Bookings = "bookings";
    public const string Payments = "payments";
    public const string Ticketing = "ticketing";
    public const string Notifications = "notifications";
    public const string Platform = "platform";
}
