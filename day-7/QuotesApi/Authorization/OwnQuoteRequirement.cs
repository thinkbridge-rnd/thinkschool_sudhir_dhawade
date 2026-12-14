using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Authorization;

public sealed class OwnQuoteRequirement : IAuthorizationRequirement { }
