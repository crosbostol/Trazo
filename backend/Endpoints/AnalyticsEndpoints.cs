using Progress.Api.Analytics;

namespace Progress.Api.Endpoints;

internal static class AnalyticsEndpoints
{
    public static IServiceCollection AddAnalytics(this IServiceCollection services, bool useCosmos)
    {
        services.AddOptions<AnalyticsOptions>().BindConfiguration("Analytics")
            .Validate(x => x.IsValid(), "Revisa los umbrales de Analytics.").ValidateOnStart();
        if (useCosmos)
        {
            services.AddScoped<IAnalyticsFeed, CosmosAnalyticsFeed>();
            services.AddScoped<IAnalyticsSource, CosmosAnalyticsSource>();
        }
        else services.AddScoped<IAnalyticsSource, SqlAnalyticsSource>();
        return services.AddScoped<AnalyticsService>();
    }

    public static void MapAnalytics(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/analytics", async Task<IResult> (string? from, string? to, bool? includeStrength,
            AnalyticsService service, CancellationToken ct) =>
        {
            var period = AnalysisPeriod.Create(from, to, service.Today, service.Options);
            if (period == null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["range"] = [$"Indica ambas fechas AAAA-MM-DD en orden, hasta {service.Options.MaxWeeks} semanas, con inicio como máximo hoy."]
                });
            try
            {
                return Results.Ok(await service.Analyze(period, includeStrength == true, ct));
            }
            catch (AnalysisTooLargeException)
            {
                return Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
                    title: "Demasiados registros para este análisis. Acorta el período o excluye el detalle de fuerza.",
                    extensions: new Dictionary<string, object?> { ["code"] = "analytics_limit" });
            }
        }).WithTags("Analytics").Produces<AnalysisReport>().ProducesValidationProblem()
          .ProducesProblem(422).RequireAuthorization();
    }
}
