using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;

namespace Racha.Api.Data;

/// <summary>
/// O passo de banco, antes de a API atender: aplica as migrations e refaz a exclusão das contas
/// que voltaram com uma cópia de segurança restaurada. Se algo falhar, a API não sobe, e nenhuma
/// conta excluída reaparece no site.
/// </summary>
public static class DatabaseUpdate
{
    public static async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RachaDbContext>().Database.MigrateAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().RedoAsync(cancellationToken);
    }
}
