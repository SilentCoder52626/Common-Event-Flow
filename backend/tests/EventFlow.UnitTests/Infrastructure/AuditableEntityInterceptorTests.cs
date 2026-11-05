using EventFlow.Domain.Common;
using EventFlow.Infrastructure.Persistence.Interceptors;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Infrastructure;

public class AuditableEntityInterceptorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly TestClock _clock = new(T0);
    private readonly TestCurrentUser _user = new() { UserId = Guid.NewGuid() };
    private readonly string _databaseName = Guid.NewGuid().ToString();

    private sealed class Widget : AuditableEntity
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
    {
        public DbSet<Widget> Widgets => Set<Widget>();
    }

    private TestDbContext NewContext() => new(
        new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(_databaseName)
            .AddInterceptors(new AuditableEntityInterceptor(_user, _clock))
            .Options);

    private async Task<Guid> InsertWidgetAsync()
    {
        await using var db = NewContext();
        var widget = new Widget { Name = "original" };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        return widget.Id;
    }

    [Fact]
    public async Task Insert_sets_created_fields_and_leaves_updated_empty()
    {
        var id = await InsertWidgetAsync();

        await using var db = NewContext();
        var saved = await db.Widgets.SingleAsync(w => w.Id == id);
        saved.CreatedAtUtc.Should().Be(T0);
        saved.CreatedByUserId.Should().Be(_user.UserId);
        saved.UpdatedAtUtc.Should().BeNull();
        saved.UpdatedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task Insert_ignores_audit_values_supplied_by_application_code()
    {
        await using var db = NewContext();
        var widget = new Widget
        {
            CreatedAtUtc = T0.AddYears(-5),
            CreatedByUserId = Guid.NewGuid(),
            UpdatedAtUtc = T0.AddYears(-5),
        };
        db.Widgets.Add(widget);

        await db.SaveChangesAsync();

        widget.CreatedAtUtc.Should().Be(T0);
        widget.CreatedByUserId.Should().Be(_user.UserId);
        widget.UpdatedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task Update_sets_updated_fields_and_keeps_created_fields()
    {
        var id = await InsertWidgetAsync();
        var creator = _user.UserId;
        var editor = Guid.NewGuid();
        _user.UserId = editor;
        _clock.Advance(TimeSpan.FromHours(3));

        await using (var db = NewContext())
        {
            var widget = await db.Widgets.SingleAsync(w => w.Id == id);
            widget.Name = "changed";
            await db.SaveChangesAsync();
        }

        await using var verify = NewContext();
        var saved = await verify.Widgets.SingleAsync(w => w.Id == id);
        saved.CreatedAtUtc.Should().Be(T0);
        saved.CreatedByUserId.Should().Be(creator);
        saved.UpdatedAtUtc.Should().Be(T0.AddHours(3));
        saved.UpdatedByUserId.Should().Be(editor);
    }

    [Fact]
    public async Task Update_cannot_overwrite_created_fields()
    {
        var id = await InsertWidgetAsync();
        var creator = _user.UserId;

        await using (var db = NewContext())
        {
            var widget = await db.Widgets.SingleAsync(w => w.Id == id);
            widget.Name = "changed";
            widget.CreatedAtUtc = T0.AddYears(10);
            widget.CreatedByUserId = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        await using var verify = NewContext();
        var saved = await verify.Widgets.SingleAsync(w => w.Id == id);
        saved.CreatedAtUtc.Should().Be(T0);
        saved.CreatedByUserId.Should().Be(creator);
    }

    [Fact]
    public async Task Anonymous_operations_record_null_user()
    {
        _user.UserId = null;

        var id = await InsertWidgetAsync();

        await using var db = NewContext();
        (await db.Widgets.SingleAsync(w => w.Id == id)).CreatedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task Unchanged_entities_are_not_stamped()
    {
        var id = await InsertWidgetAsync();
        _clock.Advance(TimeSpan.FromHours(1));

        await using var db = NewContext();
        var widget = await db.Widgets.SingleAsync(w => w.Id == id);
        await db.SaveChangesAsync();

        widget.UpdatedAtUtc.Should().BeNull();
    }
}
