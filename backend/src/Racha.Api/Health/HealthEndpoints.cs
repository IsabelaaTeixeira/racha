using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Data;

namespace Racha.Api.Health;

/// <summary>O /api/health: diz se a API está no ar e consegue falar com o banco.</summary>
public static partial class HealthEndpoints
{
    public static RouteGroupBuilder MapHealth(this RouteGroupBuilder api)
    {
        api.MapGet("/health", CheckAsync)
            .WithTags("health")
            .Produces<HealthResponse>(StatusCodes.Status200OK)
            .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable);
        return api;
    }

    private static async Task<IResult> CheckAsync(
        RachaDbContext db, ILoggerFactory logs, CancellationToken cancellationToken)
    {
        try
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1", cancellationToken);
            return TypedResults.Ok(new HealthResponse("ok", "ok"));
        }
        // Só as falhas de conexão com o banco. Qualquer outro erro continua sendo um erro da API.
        catch (Exception error) when (error is DbException or TimeoutException or InvalidOperationException)
        {
            DatabaseUnreachable(logs.CreateLogger("Racha.Api.Health"), error);
            return TypedResults.Json(
                new HealthResponse("error", "unreachable"),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Health check: banco de dados inacessível")]
    private static partial void DatabaseUnreachable(ILogger logger, Exception error);
}

/// <summary>Resposta do /api/health: "ok"/"ok", ou "error"/"unreachable" com o status 503.</summary>
public sealed record HealthResponse(string Status, string Database);
