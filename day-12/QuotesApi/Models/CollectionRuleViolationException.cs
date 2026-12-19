namespace QuotesApi.Models;

// Own type so GlobalExceptionHandler can answer 400 (client error) instead of 500.
public class CollectionRuleViolationException(string message)
    : Exception(message);
