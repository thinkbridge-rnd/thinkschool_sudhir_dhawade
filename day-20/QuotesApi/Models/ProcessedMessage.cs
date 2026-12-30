namespace QuotesApi.Models;

// One row = this handler already did its work for this message. Key: (MessageId, Handler).
public class ProcessedMessage
{
    public string MessageId { get; set; } = string.Empty;

    public string Handler { get; set; } = string.Empty;
}
