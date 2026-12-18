using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

// The EF Core "database context": the app's gateway to the database.
// Each DbSet below is one table. You write LINQ (db.Quotes.Where(...)) and EF Core turns
// it into SQL. One instance is created per HTTP request (scoped).
//
// The table layout is also kept in the Migrations/ folder. After changing a model or this
// file, create a new migration (dotnet ef migrations add <Name>) so the database follows.
public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    // Extra mapping rules that EF Core can't guess from the classes alone.
    // User and RefreshToken use EF's defaults (e.g. a property named Id = primary key).
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Soft delete: DELETE /api/quotes/{id} only sets IsDeleted = true. This "global query
        // filter" makes EF add "WHERE IsDeleted = 0" to EVERY query on Quotes, so a deleted
        // quote is hidden everywhere (list, count, get by id, ownership check, adding it to
        // a collection) without each query having to remember it.
        // The row stays in the table. To see deleted quotes on purpose (e.g. an admin
        // "restore" feature) use db.Quotes.IgnoreQueryFilters().
        // Query filters are not part of the database schema, so no migration is needed.
        modelBuilder.Entity<Quote>().HasQueryFilter(q => !q.IsDeleted);

        
        // Author was nvarchar(max), which SQL Server cannot index. 200 matches the
        // length rule in Quote.Create.
        modelBuilder.Entity<Quote>(quote =>
        {
            quote.Property(q => q.Author).HasMaxLength(200);

            // Key order matters: IsDeleted first because every query filters IsDeleted = 0
            // (the soft-delete filter), then Author for the GROUP BY and Author = @author.
            quote.HasIndex(q => new { q.IsDeleted, q.Author });
        });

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

            // Index: collections are always looked up by owner, so make that fast.
            collection.HasIndex(c => c.OwnerId);

            // CollectionItem is a "value object" (no id of its own; it only exists inside a
            // collection). EF Core stores it as an "owned" type in its own table,
            // CollectionItems, with a CollectionId column pointing back to the collection.
            // Owned items are always loaded and saved together with their collection.
            collection.OwnsMany(c => c.Items, items =>
            {
                items.ToTable("CollectionItems");
                items.WithOwner().HasForeignKey("CollectionId");

                // Primary key = (CollectionId, QuoteId). Besides identifying a row, it makes
                // the database itself refuse the same quote twice in one collection.
                items.HasKey("CollectionId", nameof(CollectionItem.QuoteId));

                // QuoteId is a reference to an existing quote, not a new number the
                // database should generate.
                items.Property(i => i.QuoteId).ValueGeneratedNever();
                items.Property(i => i.AddedAt).IsRequired();
            });

            // Collection.Items is read-only from outside. EF must load and save the items
            // through the private _items list instead.
            collection.Navigation(c => c.Items)
                .UsePropertyAccessMode(PropertyAccessMode.Field)
                .HasField("_items");
        });
    }
}
