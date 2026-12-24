using Microsoft.EntityFrameworkCore;
using Racha.Api.Backup;
using Racha.Api.Data;
using Racha.Api.Email;
using Racha.Api.Groups;
using Racha.Api.Settling;

namespace Racha.Api.Accounts;

public enum DeletionOutcome
{
    Done,

    /// <summary>Excluir a conta pede um login recente.</summary>
    Reauthenticate,
}

/// <summary>O que acontece com um racha quando a conta é excluída, para a tela avisar antes.</summary>
public static class GroupFates
{
    /// <summary>Outra pessoa com conta continua no racha: ele segue, com o nome da pessoa sem conta.</summary>
    public const string Stays = "stays";

    /// <summary>Só a pessoa tinha conta e ninguém deve nada: o racha é apagado junto.</summary>
    public const string Deleted = "deleted";

    /// <summary>
    /// Só a pessoa tinha conta, mas ainda há dívida ou comanda aberta: o racha fica, sem ninguém
    /// com conta. O link de consulta continua, e quem entrar pelo convite vira admin.
    /// </summary>
    public const string Unattended = "unattended";
}

/// <summary>Uma dívida, com o nome de quem está do outro lado e o valor em centavos.</summary>
public sealed record DebtLine(string Name, long Amount);

/// <summary>Um racha da pessoa e o que acontece com ele quando ela excluir a conta.</summary>
/// <param name="Fate">Um dos valores de <see cref="GroupFates"/>.</param>
/// <param name="NewAdmin">Quem vira admin, se a pessoa é a única admin e outra pessoa com conta fica.</param>
public sealed record GroupDeletionPreview(
    Guid Id, string Name, string Fate, string? NewAdmin, IReadOnlyList<DebtLine> YouOwe, IReadOnlyList<DebtLine> OwedToYou);

/// <summary>Tudo o que a tela de excluir mostra antes da confirmação.</summary>
/// <param name="RecentLogin">Se o login é recente o bastante para excluir sem entrar de novo.</param>
public sealed record DeletionPreview(bool RecentLogin, bool HasPixKey, IReadOnlyList<GroupDeletionPreview> Groups);

/// <summary>
/// Excluir a conta (decisões de 22/12/2026). A exclusão é na hora e pede um login recente. O nome
/// da pessoa fica em cada racha, sem conta, com as contas e os saldos, como quando alguém sai do
/// racha; dívida em aberto não impede. O racha em que só ela tinha conta é apagado junto, a não
/// ser que ainda tenha dívida ou comanda aberta: aí ele fica, para ninguém perder o registro.
/// </summary>
public sealed class AccountDeletionService(
    RachaDbContext db,
    GroupService groups,
    SettlementService settlements,
    INoticeEmailSender notices,
    DeletedAccountArchive archive,
    TimeProvider time)
{
    /// <summary>O que vai acontecer em cada racha, para a pessoa saber antes de confirmar.</summary>
    public async Task<DeletionPreview> PreviewAsync(User user, DateTimeOffset sessionCreatedAt, CancellationToken cancellationToken)
    {
        var memberships = await db.Members.AsNoTracking().Include(m => m.Group)
            .Where(m => m.UserId == user.Id)
            .OrderByDescending(m => m.Group.CreatedAt).ThenBy(m => m.GroupId)
            .ToListAsync(cancellationToken);
        var previews = new List<GroupDeletionPreview>(memberships.Count);
        foreach (var you in memberships)
        {
            var view = await settlements.LoadAsync(you.Group, cancellationToken);
            var names = view.Members.ToDictionary(m => m.Id, m => m.Name);
            var others = view.Members
                .Where(m => m.Id != you.Id && m.UserId != null)
                .OrderBy(m => m.AddedAt).ThenBy(m => m.Id)
                .ToList();
            // A mesma regra de sair do racha (decisão de 20/11/2026)
            var newAdmin = you.IsAdmin && others.Count > 0 && !others.Any(m => m.IsAdmin) ? others[0].Name : null;
            var fate = others.Count > 0 ? GroupFates.Stays : StaysWithoutAccount(view) ? GroupFates.Unattended : GroupFates.Deleted;
            previews.Add(new GroupDeletionPreview(
                you.GroupId,
                you.Group.Name,
                fate,
                newAdmin,
                [.. view.Settlement.Debts.Where(d => d.From == you.Id).Select(d => new DebtLine(names[d.To], d.Amount))],
                [.. view.Settlement.Debts.Where(d => d.To == you.Id).Select(d => new DebtLine(names[d.From], d.Amount))]));
        }
        return new DeletionPreview(IsRecent(sessionCreatedAt), user.PixKey is not null, previews);
    }

    /// <summary>
    /// Exclui a conta, se o login for recente, guarda o identificador dela fora do servidor e manda o
    /// aviso por e-mail. Nem um envio nem o outro impede a exclusão, se falhar.
    /// </summary>
    public async Task<DeletionOutcome> DeleteAsync(User user, DateTimeOffset sessionCreatedAt, CancellationToken cancellationToken)
    {
        if (!IsRecent(sessionCreatedAt))
        {
            return DeletionOutcome.Reauthenticate;
        }
        var email = user.Email;
        await EraseAsync(user, cancellationToken);
        // A conta já saiu: fechar a página agora não pode interromper este envio
        await archive.SendPendingAsync(CancellationToken.None);
        await notices.SendAsync(NoticeEmail.AccountDeleted(email), cancellationToken);
        return DeletionOutcome.Done;
    }

    /// <summary>
    /// Refaz a exclusão das contas que voltaram com uma cópia de segurança restaurada: toda conta
    /// cujo identificador está entre as excluídas sai de novo, sem e-mail. Roda no passo de
    /// banco, antes de a API subir (<see cref="DatabaseUpdate"/>), e com a limpeza de hora em hora.
    /// Devolve quantas contas saíram.
    /// </summary>
    public async Task<int> RedoAsync(CancellationToken cancellationToken)
    {
        var returned = await db.Users
            .Where(u => db.DeletedAccounts.Any(d => d.UserId == u.Id))
            .ToListAsync(cancellationToken);
        foreach (var user in returned)
        {
            await EraseAsync(user, cancellationToken);
        }
        return returned.Count;
    }

    private bool IsRecent(DateTimeOffset sessionCreatedAt) => time.GetUtcNow() - sessionCreatedAt <= SessionService.RecentLogin;

    // Uma comanda aberta ainda vai virar conta: o racha fica, como com dívida
    private static bool StaysWithoutAccount(SettlementView view) => view.Settlement.Debts.Count > 0 || view.HasOpenTab;

    // Tudo numa transação: ou a conta sai de todos os rachas e some, ou nada muda
    private async Task EraseAsync(User user, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var memberships = await db.Members.Include(m => m.Group)
            .Where(m => m.UserId == user.Id)
            .ToListAsync(cancellationToken);
        foreach (var member in memberships)
        {
            // A chave que um admin informou antes de a pessoa ter conta também é dela, e sai junto
            member.PixType = null;
            member.PixKey = null;
            member.PixInformedByMemberId = null;
            member.PixInformedAt = null;
            await groups.LeaveWithinTransactionAsync(member, cancellationToken);
            var nobodyLeft = !await db.Members.AnyAsync(m => m.GroupId == member.GroupId && m.UserId != null, cancellationToken);
            if (nobodyLeft && !StaysWithoutAccount(await settlements.LoadAsync(member.Group, cancellationToken)))
            {
                await groups.DeleteWithinTransactionAsync(member.GroupId, cancellationToken);
            }
        }
        // Os pedidos de login e as tentativas erradas guardam o e-mail: saem também. As sessões
        // saem com a conta (o banco apaga em cascata)
        await db.LoginLinks.Where(l => l.Email == user.Email).ExecuteDeleteAsync(cancellationToken);
        await db.LoginCodeFailures.Where(f => f.Email == user.Email).ExecuteDeleteAsync(cancellationToken);
        if (!await db.DeletedAccounts.AnyAsync(d => d.UserId == user.Id, cancellationToken))
        {
            db.DeletedAccounts.Add(new DeletedAccount { UserId = user.Id, DeletedAt = time.GetUtcNow() });
        }
        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
