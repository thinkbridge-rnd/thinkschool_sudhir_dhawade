namespace QuotesApi.Models;

// Thrown by the Collection aggregate when an invariant would be broken.
// GlobalExceptionHandler turns it into a 400 ProblemDetails response.
public class CollectionRuleViolationException(string message)
    : Exception(message);
