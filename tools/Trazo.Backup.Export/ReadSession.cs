using System.Globalization;
using System.Net;
using Microsoft.Azure.Cosmos;
using Progress.Api.Persistence;

namespace Trazo.Backup.Export;

internal sealed class ReadMetrics
{
    internal int Attempts { get; set; }
    internal int Pages { get; set; }
    internal int Items { get; set; }
    internal int Throttled { get; set; }
    internal int Retries { get; set; }
    internal double RequestUnits { get; set; }
    internal long Bytes { get; set; }
}

internal sealed record Page(byte[] Content, string? Continuation);

internal sealed class ReadSession(ICosmosReads source, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    private const int MaxRetries = 3;
    private const int TargetRuPerSecond = 40;
    private const int MaxResponseBytes = 4 * 1024 * 1024;
    private static readonly PartitionKey Personal = new(CosmosActivityCodec.OwnerId);
    private readonly Func<TimeSpan, CancellationToken, Task> wait = delay ?? Task.Delay;
    internal ReadMetrics Metrics { get; } = new();

    internal Task<Page> InventoryAsync(string? continuation, CancellationToken ct) =>
        SendAsync(() => source.QueryAsync(new QueryDefinition(
            "SELECT c.id, c.ownerId, c.documentType, c._etag FROM c WHERE c.ownerId = @owner")
            .WithParameter("@owner", CosmosActivityCodec.OwnerId), new QueryRequestOptions
            {
                PartitionKey = Personal, MaxItemCount = 128, MaxConcurrency = 0, MaxBufferedItemCount = 0
            }, continuation, ct), query: true, ct);

    internal async Task<byte[]> ItemAsync(string id, CancellationToken ct) =>
        (await SendAsync(() => source.ReadAsync(id, Personal, ct), query: false, ct)).Content;

    private async Task<Page> SendAsync(Func<Task<ResponseMessage>> send, bool query, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            Metrics.Attempts++;
            if (attempt > 0) Metrics.Retries++;
            HttpStatusCode status;
            TimeSpan? retryAfter;
            TimeSpan pause;
            Page? page = null;
            try
            {
                using var response = await send();
                status = response.StatusCode;
                // A response is already charged even when its body is truncated
                // or reading the content is cancelled.
                pause = RecordCharge(response.Headers.RequestCharge);
                retryAfter = int.TryParse(response.Headers["x-ms-retry-after-ms"], CultureInfo.InvariantCulture,
                    out int ms) && ms >= 0 ? TimeSpan.FromMilliseconds(ms) : null;
                if (response.IsSuccessStatusCode)
                {
                    var bytes = await ReadContentAsync(response.Content, ct);
                    page = new(bytes, response.Headers.ContinuationToken);
                }
            }
            catch (CosmosException error)
            {
                status = error.StatusCode;
                pause = RecordCharge(error.RequestCharge);
                retryAfter = error.RetryAfter;
            }

            if (page is not null)
            {
                if (query) Metrics.Pages++;
                else Metrics.Items++;
                if (pause > TimeSpan.Zero) await wait(pause, ct);
                return page;
            }

            if (status == HttpStatusCode.TooManyRequests) Metrics.Throttled++;
            if (status == HttpStatusCode.NotFound)
                throw new InvalidDataException("Missing source container or document.");
            if (attempt >= MaxRetries || status is not (HttpStatusCode.TooManyRequests
                or HttpStatusCode.RequestTimeout or HttpStatusCode.ServiceUnavailable))
                throw new IOException($"Cosmos read failed (HTTP {(int)status}).");
            var backoff = TimeSpan.FromMilliseconds(250 << attempt);
            if (retryAfter > backoff) backoff = retryAfter.Value;
            if (backoff > TimeSpan.FromSeconds(30))
                throw new IOException("Server retry delay exceeds the export limit.");
            await wait(backoff > pause ? backoff : pause, ct);
        }
    }

    private TimeSpan RecordCharge(double charge)
    {
        if (!double.IsFinite(charge) || charge < 0)
            throw new InvalidDataException("Invalid request charge.");
        Metrics.RequestUnits += charge;
        // Pace sequentially after each charge, including empty and final pages.
        return TimeSpan.FromMilliseconds(Math.Ceiling(charge * 1000 / TargetRuPerSecond));
    }

    private async Task<byte[]> ReadContentAsync(Stream? content, CancellationToken ct)
    {
        if (content is null) throw new InvalidDataException("Missing response.");
        using var buffer = new MemoryStream();
        byte[] block = new byte[8192];
        int length;
        while ((length = await content.ReadAsync(block, ct)) > 0)
        {
            Metrics.Bytes += length;
            if (buffer.Length + length > MaxResponseBytes)
                throw new InvalidDataException("Response exceeds the export limit.");
            buffer.Write(block, 0, length);
        }
        return buffer.ToArray();
    }
}
