namespace Quotes.Tests.Integration;

// One SqlServerFactory (one container) shared by every [Collection("SqlServer")] class;
// classes in the collection never run in parallel with each other.
[CollectionDefinition("SqlServer")]
public class SqlServerCollection : ICollectionFixture<SqlServerFactory> { }
