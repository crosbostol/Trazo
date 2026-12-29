namespace Progress.Api.Data;

public sealed class SqlFitDetail
{
    public required string Hash { get; init; }
    public Guid ActivityId { get; init; }
    public required string Data { get; init; }
}
