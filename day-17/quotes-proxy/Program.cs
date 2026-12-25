using Azure.Core;
using Azure.Identity;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using QuotesProxy;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

string Required(string key) => builder.Configuration[key]
    ?? throw new InvalidOperationException($"{key} is not configured.");

// ManagedIdentityCredential, not DefaultAzureCredential: the default one would also accept a client
// secret from environment variables. This one can only ever use the managed identity.
builder.Services.AddSingleton<TokenCredential>(
    new ManagedIdentityCredential(
        ManagedIdentityId.FromUserAssignedClientId(Required("AZURE_CLIENT_ID"))));
builder.Services.AddSingleton(new ProxyOptions(Required("QuotesApi:Scope")));

// 40 s: under the 45 s limit Static Web Apps puts on an API call.
builder.Services.AddHttpClient<QuotesForwarder>(c =>
{
    c.BaseAddress = new Uri(Required("QuotesApi:BaseUrl"));
    c.Timeout = TimeSpan.FromSeconds(40);
});

builder.Build().Run();
