using EventFlow.Domain.Common;
using EventFlow.Infrastructure.Persistence.Interceptors;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Infrastructure;

public class ConcurrencyStampInterceptorTests
{
    private sealed class Doc : IConcurrencyStamped
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Text { get; set; } = "v1";
        public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();
        public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();
    }

    private sealed class Db(DbContextOptions<Db> options) : DbContext(options)
    {
        public DbSet<Doc> Docs => Set<Doc>();

        protected override void OnModelCreating(ModelBuilder b) => b.Entity<Doc>().Property(d => d.ConcurrencyStamp).IsConcurrencyToken();
    }

    private readonly string _name = Guid.NewGuid().ToString();

    private Db NewDb() => new(new DbContextOptionsBuilder<Db>()
        .UseInMemoryDatabase(_name).AddInterceptors(new ConcurrencyStampInterceptor()).Options);

    private async Task<(Guid Id, Guid Stamp)> InsertAsync()
    {
        await using var db = NewDb();
        var doc = new Doc();
        db.Docs.Add(doc);
        await db.SaveChangesAsync();
        return (doc.Id, doc.ConcurrencyStamp);
    }

    [Fact]
    public async Task Inserts_keep_their_initial_stamp()
    {
        await using var db = NewDb();
        var doc = new Doc();
        var initial = doc.ConcurrencyStamp;
        db.Docs.Add(doc);

        await db.SaveChangesAsync();

        doc.ConcurrencyStamp.Should().Be(initial);
    }

    [Fact]
    public async Task Each_modification_gets_a_new_stamp()
    {
        var (id, stamp) = await InsertAsync();
        await using var db = NewDb();
        var doc = await db.Docs.SingleAsync(d => d.Id == id);

        doc.Text = "v2";
        await db.SaveChangesAsync();

        doc.ConcurrencyStamp.Should().NotBe(stamp);
    }

    [Fact]
    public async Task Saving_without_changes_keeps_the_stamp()
    {
        var (id, stamp) = await InsertAsync();
        await using var db = NewDb();
        var doc = await db.Docs.SingleAsync(d => d.Id == id);

        await db.SaveChangesAsync();

        doc.ConcurrencyStamp.Should().Be(stamp);
    }

    [Fact]
    public async Task A_save_based_on_an_outdated_read_is_rejected()
    {
        var (id, _) = await InsertAsync();
        await using var first = NewDb();
        await using var second = NewDb();
        var a = await first.Docs.SingleAsync(d => d.Id == id);
        var b = await second.Docs.SingleAsync(d => d.Id == id);

        a.Text = "from A";
        await first.SaveChangesAsync();
        b.Text = "from B";
        var act = () => second.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();
    }
}
