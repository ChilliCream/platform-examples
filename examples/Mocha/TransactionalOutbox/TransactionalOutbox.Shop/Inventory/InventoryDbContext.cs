using Microsoft.EntityFrameworkCore;
using Mocha.Inbox;

namespace TransactionalOutbox.Inventory;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<LampStock> Lamps => Set<LampStock>();

    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.AddPostgresInbox();
}
