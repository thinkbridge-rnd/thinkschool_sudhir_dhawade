namespace QuotesApi.Models;

// Thrown by Collection / CollectionItem when an operation would break one of their rules
// (bad name, too many items, duplicate quote, ...).
// It has its own type so GlobalExceptionHandler can tell "the client asked for something
// invalid" (-> 400 with this message) apart from real server errors (-> 500).
public class CollectionRuleViolationException(string message)
    : Exception(message);
