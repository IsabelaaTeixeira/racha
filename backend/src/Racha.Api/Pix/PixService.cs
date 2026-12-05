using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Data;
using Racha.Api.Email;
using Racha.Api.Groups;

namespace Racha.Api.Pix;

public enum PixOutcome
{
    Done,

    /// <summary>A chave não tem o formato do tipo escolhido.</summary>
    Invalid,

    /// <summary>Trocar a própria chave pede um login recente.</summary>
    Reauthenticate,
    NotAdmin,

    /// <summary>Quem tem conta cadastra a própria chave, no perfil.</summary>
    HasAccount,

    /// <summary>Falta confirmar que a pessoa autorizou.</summary>
    NotAuthorized,
}

/// <summary>A chave de quem recebe, aberta, para montar o copia e cola.</summary>
/// <param name="InformedById">Quem informou, se for a chave de quem não tem conta.</param>
public sealed record ReceiverKey(string Type, string Key, Guid? InformedById)
{
    public string Masked => PixKeys.Mask(Type, Key);
}

/// <summary>
/// As chaves Pix (M5): a própria, no perfil, e a de quem não tem conta, informada por um admin.
/// A chave só sai aberta dentro do copia e cola, para quem deve ou recebe; na tela, mascarada.
/// </summary>
public sealed class PixService(RachaDbContext db, PixCrypto crypto, INoticeEmailSender notices, TimeProvider time)
{
    /// <summary>Trocar a própria chave pede um login feito há no máximo 10 minutos (decisão de 19/11/2026).</summary>
    public static readonly TimeSpan RecentLogin = TimeSpan.FromMinutes(10);

    public DateTimeOffset Now => time.GetUtcNow();

    /// <summary>A própria chave aberta, ou null sem chave.</summary>
    public ReceiverKey? OwnKey(User user) =>
        user.PixType is { } type && user.PixKey is { } key ? new ReceiverKey(type, crypto.Decrypt(key, user.Id), null) : null;

    /// <summary>
    /// Cadastra ou troca a própria chave. Pede um login recente (quem roubasse a sessão trocaria
    /// a chave pela dele) e manda o aviso por e-mail. A chave que um admin tinha informado para a
    /// pessoa, antes de ela ter conta, deixa de ser necessária e é apagada (rodada 2c).
    /// </summary>
    public async Task<(PixOutcome, ReceiverKey?)> SetOwnAsync(
        User user, DateTimeOffset sessionCreatedAt, string? type, string? value, CancellationToken cancellationToken)
    {
        if (Now - sessionCreatedAt > RecentLogin)
        {
            return (PixOutcome.Reauthenticate, null);
        }
        if (PixKeys.Normalize(type, value) is not { } key)
        {
            return (PixOutcome.Invalid, null);
        }
        user.PixType = type;
        user.PixKey = crypto.Encrypt(key, user.Id);
        user.PixUpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);
        await db.Members.Where(m => m.UserId == user.Id && m.PixKey != null)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.PixType, (string?)null)
                .SetProperty(m => m.PixKey, (string?)null)
                .SetProperty(m => m.PixInformedByMemberId, (Guid?)null)
                .SetProperty(m => m.PixInformedAt, (DateTimeOffset?)null), cancellationToken);
        var saved = new ReceiverKey(type!, key, null);
        await notices.SendAsync(NoticeEmail.PixChanged(user.Email, saved.Masked), cancellationToken);
        return (PixOutcome.Done, saved);
    }

    public async Task RemoveOwnAsync(User user, CancellationToken cancellationToken)
    {
        user.PixType = null;
        user.PixKey = null;
        user.PixUpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Um admin informa a chave de quem não tem conta, confirmando que a pessoa autorizou. O
    /// histórico registra quem informou, sem a chave.
    /// </summary>
    public async Task<(PixOutcome, ReceiverKey?)> SetInformedAsync(
        Member actor, Member member, string? type, string? value, bool authorized, CancellationToken cancellationToken)
    {
        var check = CheckInformed(actor, member);
        if (check != PixOutcome.Done)
        {
            return (check, null);
        }
        if (!authorized)
        {
            return (PixOutcome.NotAuthorized, null);
        }
        if (PixKeys.Normalize(type, value) is not { } key)
        {
            return (PixOutcome.Invalid, null);
        }
        var now = Now;
        member.PixType = type;
        member.PixKey = crypto.Encrypt(key, member.Id);
        member.PixInformedByMemberId = actor.Id;
        member.PixInformedAt = now;
        db.GroupEvents.Add(GroupEvent.Of(member.GroupId, actor.Id, GroupEventTypes.PixInformed, new { memberId = member.Id, name = member.Name }, now));
        await db.SaveChangesAsync(cancellationToken);
        return (PixOutcome.Done, new ReceiverKey(type!, key, actor.Id));
    }

    public async Task<PixOutcome> RemoveInformedAsync(Member actor, Member member, CancellationToken cancellationToken)
    {
        var check = CheckInformed(actor, member);
        if (check != PixOutcome.Done || member.PixKey is null)
        {
            return check;
        }
        var now = Now;
        member.PixType = null;
        member.PixKey = null;
        member.PixInformedByMemberId = null;
        member.PixInformedAt = null;
        db.GroupEvents.Add(GroupEvent.Of(member.GroupId, actor.Id, GroupEventTypes.PixRemoved, new { memberId = member.Id, name = member.Name }, now));
        await db.SaveChangesAsync(cancellationToken);
        return PixOutcome.Done;
    }

    /// <summary>
    /// As chaves de quem recebe, abertas, das pessoas pedidas: a do perfil, para quem tem conta, e
    /// a informada, para quem não tem.
    /// </summary>
    public async Task<Dictionary<Guid, ReceiverKey>> KeysAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0)
        {
            return [];
        }
        var rows = await db.Members.AsNoTracking()
            .Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, m.PixType, m.PixKey, m.PixInformedByMemberId, m.UserId, UserType = m.User!.PixType, UserKey = m.User.PixKey })
            .ToListAsync(cancellationToken);
        var keys = new Dictionary<Guid, ReceiverKey>();
        foreach (var row in rows)
        {
            if (row.UserId is { } userId)
            {
                if (row.UserType is { } type && row.UserKey is { } key)
                {
                    keys[row.Id] = new ReceiverKey(type, crypto.Decrypt(key, userId), null);
                }
            }
            else if (row.PixType is { } type && row.PixKey is { } key)
            {
                keys[row.Id] = new ReceiverKey(type, crypto.Decrypt(key, row.Id), row.PixInformedByMemberId);
            }
        }
        return keys;
    }

    /// <summary>Quem do racha tem chave Pix (só se tem; a chave não sai).</summary>
    public Task<List<Guid>> WithKeyAsync(Guid groupId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.GroupId == groupId && (m.UserId == null ? m.PixKey != null : m.User!.PixKey != null))
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

    // Só admin, e só para quem não tem conta (quem tem cadastra a própria, no perfil)
    private static PixOutcome CheckInformed(Member actor, Member member)
    {
        if (!actor.IsAdmin)
        {
            return PixOutcome.NotAdmin;
        }
        return member.UserId is null ? PixOutcome.Done : PixOutcome.HasAccount;
    }
}
