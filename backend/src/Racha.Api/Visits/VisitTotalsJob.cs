using Microsoft.Extensions.Options;

namespace Racha.Api.Visits;

/// <summary>
/// Soma as visitas de hora em hora (<see cref="VisitTotals"/>). Só roda com a pasta dos
/// registros configurada: no desenvolvimento e nos testes, ela não existe.
/// </summary>
public sealed partial class VisitTotalsJob(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<VisitsOptions> options,
    ILogger<VisitTotalsJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.LogDirectory))
        {
            return;
        }
        // A primeira soma espera uma hora: não há pressa, e a API sobe sem ler os registros
        using var timer = new PeriodicTimer(options.Value.Interval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            // Um registro ilegível ou o banco fora do ar não derrubam a API: tenta na próxima hora
            catch (Exception error) when (error is not OperationCanceledException)
            {
                SummaryFailed(logger, error);
            }
        }
    }

    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<VisitTotals>().SummarizeAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A soma das visitas do dia falhou")]
    private static partial void SummaryFailed(ILogger logger, Exception error);
}
