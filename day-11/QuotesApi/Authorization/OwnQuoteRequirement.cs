using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Authorization;

// A marker that says "the caller must own this quote". It holds no data.
// The "can-delete-own-quote" policy requires it, and OwnQuoteHandler is the code that
// decides whether it is met.
public sealed class OwnQuoteRequirement : IAuthorizationRequirement { }
