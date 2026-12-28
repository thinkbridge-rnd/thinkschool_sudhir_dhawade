using System.Threading.Channels;

namespace QuotesApi.BackgroundJobs;

public sealed record EmailJob(int QuoteId, string Author, string Text);

// In memory only: jobs still waiting when the app stops are lost.
public sealed class EmailQueue
{
    private const int MaxJobs = 100;

    // With FullMode.Wait, TryWrite returns false when full. The Drop modes would return true
    // and lose a job silently.
    private readonly Channel<EmailJob> _channel = Channel.CreateBounded<EmailJob>(
        new BoundedChannelOptions(MaxJobs) { FullMode = BoundedChannelFullMode.Wait });

    public int Count => _channel.Reader.Count;

    // Never waits. False means the queue is full and the job was not added.
    public bool TryAdd(EmailJob job) => _channel.Writer.TryWrite(job);

    public ValueTask<EmailJob> ReadAsync(CancellationToken ct) => _channel.Reader.ReadAsync(ct);
}
