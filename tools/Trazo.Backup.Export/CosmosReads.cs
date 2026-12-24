using Azure.Identity;
using Microsoft.Azure.Cosmos;

namespace Trazo.Backup.Export;

// No client or credentials are needed for the in-memory implementation.
internal interface ICosmosReads
{
    Task<ResponseMessage> QueryAsync(QueryDefinition query, QueryRequestOptions options,
        string? continuation, CancellationToken ct);
    Task<ResponseMessage> ReadAsync(string id, PartitionKey partition, CancellationToken ct);
}

internal sealed class CosmosReads : ICosmosReads, IDisposable
{
    private readonly CosmosClient client;
    private readonly Container records;

    internal static Uri Endpoint(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.PathAndQuery != "/" || uri.Fragment.Length != 0 ||
            !uri.Host.EndsWith(".documents.azure.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Split('.').Length != 4 || uri.Host.StartsWith('.'))
            throw new ArgumentException("Invalid Cosmos endpoint.");
        return uri;
    }

    internal static CosmosClientOptions Options() => new()
    {
        ApplicationName = "TrazoBackup",
        ConnectionMode = ConnectionMode.Gateway,
        ConsistencyLevel = ConsistencyLevel.Session,
        RequestTimeout = TimeSpan.FromSeconds(30),
        MaxRetryAttemptsOnRateLimitedRequests = 0, // Account for throttling in ReadSession.
        CosmosClientTelemetryOptions = new()
        {
            DisableSendingMetricsToService = true,
            DisableDistributedTracing = true
        }
    };

    internal CosmosReads(string endpoint)
    {
        client = new CosmosClient(Endpoint(endpoint).AbsoluteUri, new AzureCliCredential(), Options());
        records = client.GetContainer("trazo", "records");
    }

    public async Task<ResponseMessage> QueryAsync(QueryDefinition query, QueryRequestOptions options,
        string? continuation, CancellationToken ct)
    {
        using var iterator = records.GetItemQueryStreamIterator(query, continuation, options);
        return await iterator.ReadNextAsync(ct);
    }

    public Task<ResponseMessage> ReadAsync(string id, PartitionKey partition, CancellationToken ct) =>
        records.ReadItemStreamAsync(id, partition, cancellationToken: ct);

    public void Dispose() => client.Dispose();
}
