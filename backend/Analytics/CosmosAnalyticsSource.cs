using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Azure.Cosmos;
using Progress.Api.Persistence;

namespace Progress.Api.Analytics;

internal interface IAnalyticsFeed
{
    IAsyncEnumerable<AnalysisPage<T>> Pages<T>(QueryDefinition query, QueryRequestOptions options, CancellationToken ct);
}

internal sealed class CosmosAnalyticsFeed(CosmosRecordStore store) : IAnalyticsFeed
{
    public async IAsyncEnumerable<AnalysisPage<T>> Pages<T>(QueryDefinition query, QueryRequestOptions options,
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var iterator = store.OpenQuery<T>(query, options);
        while (iterator.HasMoreResults)
        {
            ct.ThrowIfCancellationRequested();
            FeedResponse<T> page;
            try { page = await iterator.ReadNextAsync(ct); }
            catch (CosmosException) { throw new CosmosPersistenceException(); }
            // Empty pages still have a charge and may have a continuation token.
            yield return new(page.Resource.ToArray(), page.RequestCharge);
        }
    }
}

internal sealed class CosmosAnalyticsSource(IAnalyticsFeed feed) : IAnalyticsSource
{
    internal const string ActivitySql = """
        SELECT c.id, c.date, c.type, c.durationSeconds, c.energy, c.mood, c.rpe,
          IIF(c.type = "Walking", c.walking.distanceKm, c.running.distanceKm) AS distanceKm,
          IIF(c.type = "Walking", c.walking.trainingLoad, c.running.trainingLoad) AS trainingLoad,
          c.running.averagePaceSecondsPerKm AS pace, c.running.averageHeartRate AS heartRate,
          c.running.totalAscentMeters AS ascent, c.running.totalDurationSeconds AS totalSeconds,
          c.running.movingDurationSeconds AS movingSeconds, c.running.runningDurationSeconds AS runningSeconds,
          c.running.walkingDurationSeconds AS walkingSeconds, c.running.averageCadence AS cadence,
          c.running.averageStrideLengthMeters AS stride, c.running.averagePowerWatts AS power,
          c.running.recoveryHeartRate AS recoveryHeartRate,
          IS_STRING(c.fitHash) AS hasFit, c.fitMetrics
        FROM c WHERE c.documentType = "activity" AND c.date >= @from AND c.date <= @to
        """;
    private const string StrengthSql = """
        SELECT c.id AS activityId, c.date, c.createdAt, e.id AS exerciseId,
          e["order"] AS exerciseOrder, e.exerciseName AS name, s.id AS setId,
          s.setNumber, s.reps, s.weightKg, s.durationSeconds, s.side
        FROM c JOIN e IN c.exercises JOIN s IN e.sets
        WHERE c.documentType = "activity" AND c.type = "Strength" AND c.date >= @from AND c.date <= @to
        """;

    public IAsyncEnumerable<AnalysisPage<ActivityRow>> Activities(DateRange range, CancellationToken ct) =>
        Read<ActivityRow>(ActivitySql, range, ct);

    public IAsyncEnumerable<AnalysisPage<StrengthRow>> Strength(DateRange range, CancellationToken ct) =>
        Read<StrengthRow>(StrengthSql, range, ct);

    private IAsyncEnumerable<AnalysisPage<T>> Read<T>(string sql, DateRange range, CancellationToken ct) =>
        feed.Pages<T>(new QueryDefinition(sql)
            .WithParameter("@from", range.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .WithParameter("@to", range.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new QueryRequestOptions { PartitionKey = new PartitionKey(CosmosRecordStore.OwnerId),
                MaxItemCount = AnalyticsOptions.PageSize }, ct);
}
