using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RefreshToken>()
            .HasIndex(t => t.Token)
            .IsUnique();

        modelBuilder.Entity<Collection>(collection =>
        {
            collection.HasKey(c => c.Id);

            collection.Property(c => c.Name)
                .HasMaxLength(Collection.NameMaxLength)
                .IsRequired();

            collection.Property(c => c.OwnerId)
                .HasMaxLength(100)
                .IsRequired();

            collection.HasIndex(c => c.OwnerId);

            // CollectionItem is a value object -> owned type in its own table.
            // EF writes through the private _items field, not the read-only property.
            collection.OwnsMany(c => c.Items, items =>
            {
                items.ToTable("CollectionItems");
                items.WithOwner().HasForeignKey("CollectionId");

                // Composite key also blocks duplicate QuoteIds at the database level.
                items.HasKey("CollectionId", nameof(CollectionItem.QuoteId));

                items.Property(i => i.QuoteId).ValueGeneratedNever();
                items.Property(i => i.AddedAt).IsRequired();
            });

            collection.Navigation(c => c.Items)
                .UsePropertyAccessMode(PropertyAccessMode.Field)
                .HasField("_items");
        });
    }
}
