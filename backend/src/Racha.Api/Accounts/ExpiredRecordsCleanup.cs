using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Racha.Api.Data;

namespace Racha.Api.Accounts;

/// <summary>
/// Apaga de hora em hora as sessões e os links de login vencidos e as contas e os pagamentos
/// apagados que já não dá para desfazer. Eles já não valem (a busca confere o vencimento); a limpeza só evita
/// guardar o que não serve mais para nada. Também refaz a exclusão das contas excluídas que
/// voltaram com uma cópia de segurança (<see cref="AccountDeletionService.RedoAsync"/>) e manda para
/// fora do servidor os identificadores que não foram na hora (<see cref="Backup.DeletedAccountArchive"/>).
/// </summary>
public sealed partial class ExpiredRecordsCleanup(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<AccountsOptions> options,
    ILogger<ExpiredRecordsCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CleanupInterval, time);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            // Um banco fora do ar não derruba a API: a limpeza tenta de novo na próxima hora
            catch (Exception error) when (error is not OperationCanceledException)
            {
                CleanupFailed(logger, error);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma rodada da limpeza. Devolve quantas linhas foram apagadas.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RachaDbContext>();
        var now = time.GetUtcNow();
        var sessions = await db.Sessions.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        var links = await db.LoginLinks.Where(l => l.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        // As tentativas erradas de código só contam por 24 horas
        var dayStart = now - TimeSpan.FromDays(1);
        var failures = await db.LoginCodeFailures.Where(f => f.FailedAt <= dayStart).ExecuteDeleteAsync(cancellationToken);
        // As contas apagadas ficam guardadas só enquanto dá para desfazer
        var undoStart = now - Expenses.ExpenseService.UndoWindow;
        var expenses = await db.Expenses.Where(e => e.DeletedAt != null && e.DeletedAt <= undoStart).ExecuteDeleteAsync(cancellationToken);
        var payments = await db.Payments.Where(p => p.DeletedAt != null && p.DeletedAt <= undoStart).ExecuteDeleteAsync(cancellationToken);
        // Os pedidos tirados da comanda, e os que viraram conta, também
        var orders = await db.TabOrders
            .Where(o => (o.DeletedAt != null && o.DeletedAt <= undoStart) || (o.ClosedAt != null && o.ClosedAt <= undoStart))
            .ExecuteDeleteAsync(cancellationToken);
        // A chave Pix informada de quem não tem conta, quando o Racha rápido encerra e o link vence
        var keys = await scope.ServiceProvider.GetRequiredService<Sharing.ViewLinkService>().PurgeInformedKeysAsync(cancellationToken);
        // Uma conta excluída que voltou com uma cópia de segurança restaurada sai de novo; depois do
        // prazo das cópias, o identificador da conta excluída também sai
        var redone = await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().RedoAsync(cancellationToken);
        var deletedStart = now - options.Value.DeletedAccountRetention;
        var deleted = await db.DeletedAccounts.Where(d => d.DeletedAt <= deletedStart).ExecuteDeleteAsync(cancellationToken);
        // Os identificadores que não foram para fora do servidor na hora da exclusão
        await scope.ServiceProvider.GetRequiredService<Backup.DeletedAccountArchive>().SendPendingAsync(cancellationToken);
        return sessions + links + failures + expenses + payments + orders + keys + redone + deleted;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A limpeza de sessões e links vencidos falhou")]
    private static partial void CleanupFailed(ILogger logger, Exception error);
}
