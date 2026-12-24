using System.Globalization;
using System.Net;
using Microsoft.Azure.Cosmos;
using Trazo.Backup.Export;

internal sealed class FakeReads : ICosmosReads
{
    internal readonly List<string?> Continuations = [];
    internal readonly List<string> ReadIds = [];
    internal readonly List<TimeSpan> Waits = [];
    internal Func<string?, ResponseMessage> Query = _ => throw new Exception("Unexpected query");
    internal Func<string, ResponseMessage> Read = _ => throw new Exception("Unexpected point read");
    internal ReadSession Session() => new(this, (duration, token) =>
    {
        token.ThrowIfCancellationRequested();
        Waits.Add(duration);
        return Task.CompletedTask;
    });

    internal static ResponseMessage Reply(byte[]? content = null, string? next = null,
        HttpStatusCode status = HttpStatusCode.OK, double charge = 1, int? retryMs = null)
    {
        var response = new ResponseMessage(status);
        response.Headers.Add("x-ms-request-charge", charge.ToString(CultureInfo.InvariantCulture));
        if (retryMs.HasValue) response.Headers.Add("x-ms-retry-after-ms", retryMs.Value.ToString());
        if (next != null) response.Headers.Add("x-ms-continuation", next);
        if (content != null) response.Content = new MemoryStream(content);
        return response;
    }

    public Task<ResponseMessage> QueryAsync(QueryDefinition query, QueryRequestOptions options,
        string? continuation, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (query.QueryText != "SELECT c.id, c.ownerId, c.documentType, c._etag FROM c WHERE c.ownerId = @owner" ||
            query.GetQueryParameters().Single() != ("@owner", (object)"personal") ||
            options.PartitionKey != new PartitionKey("personal") || options.MaxItemCount != 128 ||
            options.MaxConcurrency != 0 || options.MaxBufferedItemCount != 0)
            throw new Exception("Inventory scope or projection changed");
        Continuations.Add(continuation);
        return Task.FromResult(Query(continuation));
    }

    public Task<ResponseMessage> ReadAsync(string id, PartitionKey partition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (partition != new PartitionKey("personal")) throw new Exception("Wrong partition");
        ReadIds.Add(id);
        return Task.FromResult(Read(id));
    }
}
