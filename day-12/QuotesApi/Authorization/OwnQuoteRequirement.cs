using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Authorization;

// Marker requirement; OwnQuoteHandler decides whether it is met.
public sealed class OwnQuoteRequirement : IAuthorizationRequirement { }
