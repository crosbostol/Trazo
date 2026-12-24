using System.Net;
using Microsoft.Azure.Cosmos;
using Trazo.Backup.Export;
using static FakeReads;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAIL " + name);
    Console.WriteLine($"PASS {++passed} {name}");
}

async Task Reject<T>(Func<Task> operation, string name) where T : Exception
{
    try { await operation(); }
    catch (T) { Check(true, name); return; }
    throw new Exception("Expected rejection: " + name);
}

Check(CosmosReads.Endpoint("https://synthetic.documents.azure.com").Scheme == "https" &&
    CosmosReads.Options() is { MaxRetryAttemptsOnRateLimitedRequests: 0, ConnectionMode: ConnectionMode.Gateway },
    "HTTPS only, explicit retry policy");
foreach (string bad in new[] { "http://synthetic.documents.azure.com", "https://example.org",
    "https://example.documents.azure.com:8443", "https://a.documents.azure.com/?key=invalid",
    "https://user@a.documents.azure.com", "https://example.documents.azure.com/other" })
    await Reject<ArgumentException>(() => Task.FromResult(CosmosReads.Endpoint(bad)), "endpoint rejected");

var fake = new FakeReads();
fake.Query = _ => fake.Continuations.Count == 1
    ? Reply(status: HttpStatusCode.TooManyRequests, charge: 0.5, retryMs: 525)
    : Reply("{}"u8.ToArray(), "next", charge: 4);
fake.Read = _ => Reply("[]"u8.ToArray(), charge: 1.2);
var session = fake.Session();
var page = await session.InventoryAsync("same", default);
await session.ItemAsync("example", default);
Check(page.Continuation == "next" && fake.Continuations.SequenceEqual(["same", "same"]) &&
    session.Metrics is { Attempts: 3, Throttled: 1, Retries: 1, RequestUnits: 5.7, Pages: 1, Items: 1, Bytes: 4 },
    "retry same token and account for empty pages, charge and bytes");
Check(fake.Waits.Select(t => t.TotalMilliseconds).SequenceEqual([525d, 100d, 30d]), "retry-after and 40 RU/s pacing");

fake.Read = _ => Reply(status: HttpStatusCode.TooManyRequests);
session = fake.Session();
await Reject<IOException>(() => session.ItemAsync("example", default), "bounded retries");
Check(session.Metrics is { Attempts: 4, Throttled: 4, Retries: 3 }, "including exhausted 429s");
fake.Read = _ => Reply(status: HttpStatusCode.Forbidden);
session = fake.Session();
await Reject<IOException>(() => session.ItemAsync("example", default), "forbidden");
Check(session.Metrics.Retries == 0, "no retry on permission errors");
fake.Read = _ => Reply(status: HttpStatusCode.ServiceUnavailable, retryMs: 31000);
await Reject<IOException>(() => fake.Session().ItemAsync("example", default), "never retry before long retry-after");
fake.Read = _ => Reply(new byte[4 * 1024 * 1024 + 1]);
await Reject<InvalidDataException>(() => fake.Session().ItemAsync("example", default), "bounded response");
using var cancellation = new CancellationTokenSource();
fake.Read = _ => Reply(status: HttpStatusCode.RequestTimeout);
session = new(fake, (_, token) => { cancellation.Cancel(); return Task.FromCanceled(token); });
await Reject<OperationCanceledException>(() => session.ItemAsync("example", cancellation.Token), "cancel during backoff");
Check(session.Metrics.Attempts == 1, "no request after cancellation");

Console.WriteLine($"Total {passed} synthetic export checks");
