using Microsoft.EntityFrameworkCore;
using Mocha.Outbox;

namespace TransactionalOutbox.Orders;

public sealed class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.AddPostgresOutbox();
}
