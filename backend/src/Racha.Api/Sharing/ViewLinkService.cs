using Microsoft.EntityFrameworkCore;
using Racha.Api.Data;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Settling;
using Racha.Api.Tabs;

namespace Racha.Api.Sharing;

public enum LinkOutcome
{
    Done,
    NotAdmin,

    /// <summary>Só o link do Racha fixo se renova (o do rápido vale até 7 dias depois de encerrar).</summary>
    NotOngoing,
}

/// <summary>O que o link de consulta mostra: o racha, o acerto, a comanda e quem tem chave Pix.</summary>
public sealed record LinkView(Group Group, SettlementView Settlement, IReadOnlyList<TabOrder> Orders, IReadOnlySet<Guid> WithPix, DateTimeOffset? ExpiresAt);

/// <summary>
/// O link de consulta (rodada 2c e M5): só de leitura, para quem não tem conta ver quanto deve e
/// pagar pelo Pix. O código não fica no banco (só o hash, como no convite), o link pode ser
/// desligado a qualquer momento, e vale até 7 dias depois de o Racha rápido encerrar, ou 30 dias
/// no Racha fixo, renováveis por um admin.
/// </summary>
public sealed class ViewLinkService(
    RachaDbContext db, InviteLinks links, SettlementService settlements, TabService tabs, PixService pix, TimeProvider time)
{
    public static readonly TimeSpan QuickValidity = TimeSpan.FromDays(7);
    public static readonly TimeSpan OngoingValidity = TimeSpan.FromDays(30);

    public DateTimeOffset Now => time.GetUtcNow();

    /// <summary>O link atual. Um racha de antes do link ganha o hash na primeira vez.</summary>
    public async Task<Uri> UrlAsync(Group group, CancellationToken cancellationToken)
    {
        if (group.LinkTokenHash is null)
        {
            group.LinkTokenHash = links.ViewHash(group.Id, group.LinkVersion);
            await db.SaveChangesAsync(cancellationToken);
        }
        return links.ViewUrl(group.Id, group.LinkVersion);
    }

    /// <summary>Até quando o link vale, ou null enquanto o Racha rápido está aberto.</summary>
    public async Task<DateTimeOffset?> ExpiresAtAsync(Group group, SettlementView view, CancellationToken cancellationToken)
    {
        if (group.Kind == GroupKind.Ongoing)
        {
            return (group.LinkRenewedAt ?? group.CreatedAt) + OngoingValidity;
        }
        var status = view.Settlement.StatusOf(group, view.HasOpenTab);
        if (status == SettlementStatus.Open)
        {
            return null;
        }
        if (status == SettlementStatus.ClosedWithPending)
        {
            return group.ClosedAt!.Value + QuickValidity;
        }
        // Tudo pago: conta do último pagamento (ou da última conta, se ninguém precisou pagar)
        var lastExpense = await db.Expenses.Where(e => e.GroupId == group.Id && e.DeletedAt == null)
            .MaxAsync(e => (DateTimeOffset?)(e.UpdatedAt > e.CreatedAt ? e.UpdatedAt : e.CreatedAt), cancellationToken);
        var lastPayment = view.Payments.Count > 0 ? view.Payments.Max(p => p.RecordedAt) : (DateTimeOffset?)null;
        var settledAt = new[] { lastExpense, lastPayment }.Max() ?? group.CreatedAt;
        return settledAt + QuickValidity;
    }

    /// <summary>Liga ou desliga o link (só admin). Desligar vale na hora.</summary>
    public async Task<LinkOutcome> SetEnabledAsync(Member actor, bool enabled, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return LinkOutcome.NotAdmin;
        }
        var group = actor.Group;
        if (group.LinkEnabled != enabled)
        {
            group.LinkEnabled = enabled;
            db.GroupEvents.Add(GroupEvent.Of(group.Id, actor.Id, GroupEventTypes.LinkToggled, new { enabled }, Now));
            await db.SaveChangesAsync(cancellationToken);
        }
        return LinkOutcome.Done;
    }

    /// <summary>Renova o link do Racha fixo por mais 30 dias, a contar de agora (só admin). Renovar também liga.</summary>
    public async Task<LinkOutcome> RenewAsync(Member actor, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return LinkOutcome.NotAdmin;
        }
        var group = actor.Group;
        if (group.Kind != GroupKind.Ongoing)
        {
            return LinkOutcome.NotOngoing;
        }
        var now = Now;
        group.LinkRenewedAt = now;
        group.LinkEnabled = true;
        db.GroupEvents.Add(GroupEvent.Of(group.Id, actor.Id, GroupEventTypes.LinkRenewed, new { }, now));
        await db.SaveChangesAsync(cancellationToken);
        return LinkOutcome.Done;
    }

    /// <summary>
    /// Gera um link novo, e o antigo para de funcionar: é o que fazer se ele vazou (só admin). O
    /// prazo e o ligado ou desligado continuam como estavam.
    /// </summary>
    public async Task<LinkOutcome> ReplaceAsync(Member actor, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return LinkOutcome.NotAdmin;
        }
        var group = actor.Group;
        links.ReplaceView(group);
        db.GroupEvents.Add(GroupEvent.Of(group.Id, actor.Id, GroupEventTypes.LinkReplaced, new { }, Now));
        await db.SaveChangesAsync(cancellationToken);
        return LinkOutcome.Done;
    }

    /// <summary>O que o link mostra, ou null se o código não existe, se o link foi desligado ou se venceu.</summary>
    public async Task<LinkView?> ViewAsync(string? token, CancellationToken cancellationToken)
    {
        if (InviteLinks.HashOf(token) is not { } hash)
        {
            return null;
        }
        var group = await db.Groups.AsNoTracking().SingleOrDefaultAsync(g => g.LinkTokenHash == hash, cancellationToken);
        if (group is null || !group.LinkEnabled)
        {
            return null;
        }
        var view = await settlements.LoadAsync(group, cancellationToken);
        var expiresAt = await ExpiresAtAsync(group, view, cancellationToken);
        if (expiresAt < Now)
        {
            return null;
        }
        var orders = await tabs.ListAsync(group.Id, cancellationToken);
        var withPix = (await pix.WithKeyAsync(group.Id, cancellationToken)).ToHashSet();
        return new LinkView(group, view, orders, withPix, expiresAt);
    }

    /// <summary>
    /// A chave informada de quem não tem conta deixa de ser necessária quando o Racha rápido
    /// encerra e o link vence (rodada 2c): a limpeza apaga. Devolve quantas chaves apagou.
    /// </summary>
    public async Task<int> PurgeInformedKeysAsync(CancellationToken cancellationToken)
    {
        var groups = await db.Groups.AsNoTracking()
            .Where(g => g.Kind == GroupKind.Quick && g.Members.Any(m => m.UserId == null && m.PixKey != null))
            .ToListAsync(cancellationToken);
        var expired = new List<Guid>();
        foreach (var group in groups)
        {
            var view = await settlements.LoadAsync(group, cancellationToken);
            if (await ExpiresAtAsync(group, view, cancellationToken) < Now)
            {
                expired.Add(group.Id);
            }
        }
        if (expired.Count == 0)
        {
            return 0;
        }
        return await db.Members.Where(m => expired.Contains(m.GroupId) && m.UserId == null && m.PixKey != null)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.PixType, (string?)null)
                .SetProperty(m => m.PixKey, (string?)null)
                .SetProperty(m => m.PixInformedByMemberId, (Guid?)null)
                .SetProperty(m => m.PixInformedAt, (DateTimeOffset?)null), cancellationToken);
    }
}
