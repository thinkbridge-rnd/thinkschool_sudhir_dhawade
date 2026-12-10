namespace QuotesApi.Services;

public sealed class JwtOptions
{
    public string Key { get; set; } = string.Empty;
    public int AccessMinutes { get; set; } = 15;
}
