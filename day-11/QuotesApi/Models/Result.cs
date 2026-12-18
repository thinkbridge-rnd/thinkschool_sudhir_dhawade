namespace QuotesApi.Models;

// The result of an operation that can fail for an EXPECTED reason (like invalid input),
// without using exceptions. Either Value is set (success) or Error is set (failure).
//
// Usage:
//   var result = Quote.Create(...);
//   if (!result.IsSuccess) return BadRequest(result.Error);
//   use result.Value
public sealed record Result<T>(T? Value, string? Error)
{
    public bool IsSuccess => Error is null;

    public static Result<T> Ok(T value) => new(value, null);
    public static Result<T> Fail(string error) => new(default, error);
}
