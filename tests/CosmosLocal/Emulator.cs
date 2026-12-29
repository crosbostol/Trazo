using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Progress.Api.Persistence;
using Trazo.Backup.Export;

namespace Trazo.CosmosLocal;

// Neither the endpoint nor a database name can be supplied by the caller.
internal sealed class Emulator(string key)
{
    private const string Endpoint = "https://localhost:8081/";
    internal string DatabaseName { get; } = "trazo_test_" + Guid.NewGuid().ToString("N");

    private static async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var destination = context.DnsEndPoint;
        RequireLocal(destination);
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(IPAddress.Loopback, 8081, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }

    private static void RequireLocal(DnsEndPoint destination)
    {
        if (destination.Host != "localhost" || destination.Port != 8081)
            throw new InvalidOperationException("Only the local emulator is allowed.");
    }

    internal CosmosClient ExportClient() => Client(export: true);

    private CosmosClient Client(bool export = false)
    {
        if (Convert.FromBase64String(key).Length != 64) throw new InvalidOperationException("Expected local key.");
        var options = CosmosReads.Options();
        if (!export)
        {
            // Match the API retry policy. The exporter handles its own throttling in ReadSession.
            options.MaxRetryAttemptsOnRateLimitedRequests = 5;
            options.MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromSeconds(20);
        }
        options.LimitToEndpoint = true;
        options.UseSystemTextJsonSerializerWithOptions = CosmosRecordStore.JsonOptions;
        options.HttpClientFactory = () => new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false, ConnectCallback = Connect
        });
        return new CosmosClient(Endpoint, key, options);
    }

    internal CosmosRecordStore Store(string name) => new(Client(), DatabaseName, name);

    internal static ContainerProperties Schema(string name)
    {
        using var template = JsonDocument.Parse(File.ReadAllBytes("infrastructure/near-zero/cosmos-free.json"));
        var resource = template.RootElement.GetProperty("resources").EnumerateArray()
            .Single(r => r.GetProperty("type").GetString()!.EndsWith("/sqlDatabases/containers"))
            .GetProperty("properties").GetProperty("resource");
        var path = resource.GetProperty("partitionKey").GetProperty("paths")[0].GetString();
        if (path != "/ownerId") throw new InvalidDataException("Unexpected partition.");
        var schema = new ContainerProperties(name, path) { PartitionKeyDefinitionVersion = PartitionKeyDefinitionVersion.V2 };
        var policy = resource.GetProperty("indexingPolicy");
        foreach (var included in policy.GetProperty("includedPaths").EnumerateArray())
            schema.IndexingPolicy.IncludedPaths.Add(new IncludedPath { Path = included.GetProperty("path").GetString() });
        foreach (var excluded in policy.GetProperty("excludedPaths").EnumerateArray())
            schema.IndexingPolicy.ExcludedPaths.Add(new ExcludedPath { Path = excluded.GetProperty("path").GetString() });
        foreach (var index in policy.GetProperty("compositeIndexes").EnumerateArray())
        {
            var paths = new System.Collections.ObjectModel.Collection<CompositePath>();
            foreach (var property in index.EnumerateArray())
                paths.Add(new CompositePath { Path = property.GetProperty("path").GetString(),
                    Order = Enum.Parse<CompositePathSortOrder>(property.GetProperty("order").GetString()!, true) });
            schema.IndexingPolicy.CompositeIndexes.Add(paths);
        }
        return schema;
    }

    internal static void Check()
    {
        RequireLocal(new("localhost", 8081));
        foreach (var wrong in new DnsEndPoint[] { new("localhost", 443), new("localhost.example", 8081),
            new("example.documents.azure.com", 8081), new("192.0.2.1", 8081) })
        {
            try { RequireLocal(wrong); throw new Exception("Unexpected destination accepted."); }
            catch (InvalidOperationException) { }
        }
        var schema = Schema("records");
        if (schema.PartitionKeyPath != "/ownerId" || schema.IndexingPolicy.ExcludedPaths.Count != 4 ||
            schema.IndexingPolicy.IncludedPaths.Single().Path != "/*" ||
            schema.IndexingPolicy.CompositeIndexes.Single().Any(p => p.Order != CompositePathSortOrder.Descending) ||
            !schema.IndexingPolicy.CompositeIndexes.Single().Select(p => p.Path).SequenceEqual(["/date", "/createdAt", "/id"]))
            throw new InvalidDataException();
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Cosmos:Endpoint"] = Endpoint }).Build();
        try { using var store = new CosmosRecordStore(config); throw new Exception("API accepted loopback."); }
        catch (InvalidOperationException e) when (e.Message.Contains("Cosmos:Endpoint")) { }
        try { CosmosReads.Endpoint(Endpoint); throw new Exception("Exporter accepted loopback."); }
        catch (ArgumentException) { }
        var test = new Emulator(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)));
        using var valid = test.Store("records");
        using var client = test.Client();
        foreach (var (db, container) in new[] { ("trazo", "records"), ("trazo_test_fake", "records"),
                     (test.DatabaseName, "unknown") })
        {
            try { using var invalid = new CosmosRecordStore(client, db, container); throw new Exception("Bad target."); }
            catch (ArgumentException) { }
        }
        Console.WriteLine("PASS loopback transport, schema and production endpoint guards");
    }

    internal async Task RunAsync(Func<Database, Task> run, CancellationToken ct)
    {
        using var client = Client();
        // Create, never CreateIfNotExists. On conflict or indeterminate creation do not delete anything.
        var result = await client.CreateDatabaseAsync(DatabaseName, cancellationToken: ct);
        if (result.StatusCode != HttpStatusCode.Created || result.Resource.Id != DatabaseName)
            throw new InvalidOperationException("No new test database.");
        var db = result.Database;
        try
        {
            var expected = Schema("records");
            var created = await db.CreateContainerAsync(expected, 400, cancellationToken: ct);
            var schema = (await created.Container.ReadContainerAsync(cancellationToken: ct)).Resource;
            if (schema.PartitionKeyPath != "/ownerId" ||
                !schema.IndexingPolicy.CompositeIndexes.Single().Select(p => (p.Path, p.Order))
                    .SequenceEqual(expected.IndexingPolicy.CompositeIndexes.Single().Select(p => (p.Path, p.Order))))
                throw new InvalidDataException("Index or partition mismatch.");
            await run(db);
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await db.DeleteAsync(cancellationToken: cleanup.Token);
            using var check = await db.ReadStreamAsync(cancellationToken: cleanup.Token);
            if (check.StatusCode != HttpStatusCode.NotFound) throw new InvalidOperationException("Cleanup unconfirmed.");
            Console.WriteLine("PASS removed disposable local database (404)");
        }
    }
}
