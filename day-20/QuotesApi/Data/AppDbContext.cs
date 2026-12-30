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

    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Soft delete: adds WHERE IsDeleted = 0 to every Quotes query.
        // Use IgnoreQueryFilters() to see deleted rows.
        modelBuilder.Entity<Quote>().HasQueryFilter(q => !q.IsDeleted);

        
        // nvarchar(max) can't be an index key; 200 matches the rule in Quote.Create.
        modelBuilder.Entity<Quote>(quote =>
        {
            quote.Property(q => q.Author).HasMaxLength(200);

            // IsDeleted first (every query filters on it), then Author for GROUP BY / lookups.
            quote.HasIndex(q => new { q.IsDeleted, q.Author });
        });

        modelBuilder.Entity<ProcessedMessage>(processed =>
        {
            // The same message is handled once per handler (email, audit).
            processed.HasKey(p => new { p.MessageId, p.Handler });

            // 128 is Service Bus's own limit for a MessageId.
            processed.Property(p => p.MessageId).HasMaxLength(128);
            processed.Property(p => p.Handler).HasMaxLength(50);
        });

        modelBuilder.Entity<OutboxMessage>()
            .HasOne(o => o.Quote)
            .WithMany()
            .HasForeignKey(o => o.QuoteId)
            .IsRequired();

        modelBuilder.Entity<Collection>(collection =>
        {
            collection.HasKey(c => c.Id);

            // Column sizes match the rules in the Collection class and the endpoint checks.
            collection.Property(c => c.Name)
                .HasMaxLength(Collection.NameMaxLength)
                .IsRequired();

            collection.Property(c => c.OwnerId)
                .HasMaxLength(100)
                .IsRequired();

            collection.HasIndex(c => c.OwnerId);

            collection.OwnsMany(c => c.Items, items =>
            {
                items.ToTable("CollectionItems");
                items.WithOwner().HasForeignKey("CollectionId");

                // The composite key also stops the same quote being added twice.
                items.HasKey("CollectionId", nameof(CollectionItem.QuoteId));

                // QuoteId references an existing quote; the database must not generate it.
                items.Property(i => i.QuoteId).ValueGeneratedNever();
                items.Property(i => i.AddedAt).IsRequired();
            });

            // Items is read-only, so EF uses the private _items field.
            collection.Navigation(c => c.Items)
                .UsePropertyAccessMode(PropertyAccessMode.Field)
                .HasField("_items");
        });
    }
}
