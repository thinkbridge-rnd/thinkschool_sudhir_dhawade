namespace Quotes.Tests.Integration;

// An xUnit "collection" groups test classes that must share one expensive object.
// Every class marked [Collection("SqlServer")] receives the SAME SqlServerFactory instance,
// so the SQL Server Docker container starts once for all of them, not once per class.
// Classes in the same collection also never run in parallel with each other.
// This class has no code; it only carries the attributes that define the collection.
[CollectionDefinition("SqlServer")]
public class SqlServerCollection : ICollectionFixture<SqlServerFactory> { }
