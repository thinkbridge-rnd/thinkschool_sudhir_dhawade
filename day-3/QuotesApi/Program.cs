using QuotesApi.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// Catch OperationCanceledException when the client disconnects and return 499.
// 499 is not an official HTTP status — it is an Nginx convention meaning
// "client closed the request". The cancelled client never sees it, but it
// appears in server logs so you can monitor long-tail requests.
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
    {
        if (!ctx.Response.HasStarted)
            ctx.Response.StatusCode = 499;
    }
});

app.UseExceptionHandler();

app.UseAuthentication();  // who are you?
app.UseAuthorization();   // are you allowed?

await app.Services.ApplyDatabaseMigrationsAsync();

app.MapAuthEndpoints();
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();

// Makes the implicit Program class visible to WebApplicationFactory in Tests.Domain.
public partial class Program { }