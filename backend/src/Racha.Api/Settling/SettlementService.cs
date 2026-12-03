using Microsoft.EntityFrameworkCore;
using Racha.Api.Data;
using Racha.Api.Expenses;
using Racha.Api.Groups;

namespace Racha.Api.Settling;

public enum PaymentOutcome
{
    Done,
    NotFound,

    /// <summary>Quem marca (ou apaga) não é quem recebe, nem um admin no lugar de quem não tem conta.</summary>
    NotAllowed,
    SamePerson,
    NotInGroup,

    /// <summary>Quem paga não deve nada a quem recebe (alguém pode ter marcado antes).</summary>
    NoDebt,

    /// <summary>O valor passa do que a pessoa deve.</summary>
    TooMuch,
    TooMany,
    NotYourChange,
    UndoExpired,
}

public enum SettingOutcome
{
    Done,
    NotAdmin,

    /// <summary>Só o Racha rápido se encerra.</summary>
    NotQuick,
    NoExpenses,

    /// <summary>Tudo já está pago: o racha se encerrou sozinho.</summary>
    Settled,

    /// <summary>Com a comanda aberta, o racha não se encerra: fecha a conta (ou tira os pedidos) antes.</summary>
    TabOpen,
}

/// <summary>O que o início precisa saber de um racha para dizer se ele está encerrado.</summary>
public sealed record GroupState(Guid Id, GroupKind Kind, bool SimplifyDebts, DateTimeOffset? ClosedAt);

/// <summary>O acerto de um racha, com as pessoas (na ordem da lista) e os pagamentos marcados.</summary>
/// <param name="HasOpenTab">Se o racha tem a comanda aberta (algum pedido anotado).</param>
public sealed record SettlementView(Settlement Settlement, IReadOnlyList<Member> Members, IReadOnlyList<Payment> Payments, bool HasOpenTab);

/// <summary>
/// O acerto dos rachas: as dívidas que faltam, os pagamentos marcados e o encerramento. Toda
/// mudança entra no histórico, na mesma gravação que a mudança, e quem fez pode desfazer logo
/// depois, como nas contas.
/// </summary>
public sealed class SettlementService(RachaDbContext db, TimeProvider time)
{
    private DateTimeOffset Now => time.GetUtcNow();

    /// <summary>O acerto de um racha, calculado na hora a partir das contas e dos pagamentos.</summary>
    public async Task<SettlementView> LoadAsync(Group group, CancellationToken cancellationToken)
    {
        var simplify = await db.Groups.Where(g => g.Id == group.Id).Select(g => g.SimplifyDebts).SingleAsync(cancellationToken);
        var members = Ordered(await db.Members.AsNoTracking().Where(m => m.GroupId == group.Id).ToListAsync(cancellationToken));
        var shares = await SharesOf([group.Id]).ToListAsync(cancellationToken);
        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.GroupId == group.Id && p.DeletedAt == null)
            .OrderByDescending(p => p.RecordedAt).ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);
        var settlement = Settlement.Compute(
            simplify,
            [.. members.Select(m => m.Id)],
            [.. shares.Select(s => s.Row)],
            [.. payments.Select(TransferOf)]);
        var openTab = await db.TabOrders.AnyAsync(o => o.GroupId == group.Id && o.DeletedAt == null && o.ClosedExpenseId == null, cancellationToken);
        return new SettlementView(settlement, members, payments, openTab);
    }

    /// <summary>
    /// Em que pé está cada racha da lista (para o início separar os encerrados). Só o Racha
    /// rápido com contas pode se encerrar, então só ele é calculado.
    /// </summary>
    public async Task<Dictionary<Guid, string>> StatusesAsync(IReadOnlyList<GroupState> groups, CancellationToken cancellationToken)
    {
        var statuses = groups.ToDictionary(g => g.Id, _ => SettlementStatus.Open);
        var quick = groups.Where(g => g.Kind == GroupKind.Quick).ToDictionary(g => g.Id);
        if (quick.Count == 0)
        {
            return statuses;
        }
        var ids = quick.Keys.ToList();
        var members = await db.Members.AsNoTracking().Where(m => ids.Contains(m.GroupId)).ToListAsync(cancellationToken);
        var shares = await SharesOf(ids).ToListAsync(cancellationToken);
        var payments = await db.Payments.AsNoTracking().Where(p => ids.Contains(p.GroupId) && p.DeletedAt == null).ToListAsync(cancellationToken);
        var openTabs = (await db.TabOrders.Where(o => ids.Contains(o.GroupId) && o.DeletedAt == null && o.ClosedExpenseId == null)
            .Select(o => o.GroupId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        foreach (var (id, group) in quick)
        {
            var settlement = Settlement.Compute(
                group.SimplifyDebts,
                [.. Ordered(members.Where(m => m.GroupId == id)).Select(m => m.Id)],
                [.. shares.Where(s => s.GroupId == id).Select(s => s.Row)],
                [.. payments.Where(p => p.GroupId == id).Select(TransferOf)]);
            statuses[id] = settlement.StatusOf(group.Kind, group.ClosedAt, openTabs.Contains(id));
        }
        return statuses;
    }

    /// <summary>
    /// Quem pode marcar um pagamento para <paramref name="receiver"/> (e apagar): a própria pessoa,
    /// ou um admin, se ela não tem conta. Só quem viu o dinheiro chegar diz que chegou.
    /// </summary>
    public static bool CanManage(Member actor, Member receiver) =>
        actor.Id == receiver.Id || (receiver.UserId is null && actor.IsAdmin);

    public bool CanUndo(Member actor, Payment payment) =>
        payment.UndoKind is not null && payment.UndoMemberId == actor.Id && payment.UndoUntil >= Now;

    /// <summary>
    /// Marca um pagamento de <paramref name="fromId"/> para <paramref name="toId"/>, de até o que
    /// a pessoa deve (o parcial vale). O valor é conferido contra a dívida de agora, com o racha
    /// travado: duas pessoas marcando a mesma dívida ao mesmo tempo não pagam duas vezes.
    /// </summary>
    public async Task<(PaymentOutcome Outcome, Payment? Payment, long Debt)> RecordAsync(
        Member actor, Guid fromId, Guid toId, long amount, CancellationToken cancellationToken)
    {
        if (fromId == toId)
        {
            return (PaymentOutcome.SamePerson, null, 0);
        }
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(actor.GroupId, cancellationToken);
        var view = await LoadAsync(actor.Group, cancellationToken);
        var from = view.Members.SingleOrDefault(m => m.Id == fromId);
        var to = view.Members.SingleOrDefault(m => m.Id == toId);
        if (from is null || to is null)
        {
            return (PaymentOutcome.NotInGroup, null, 0);
        }
        if (!CanManage(actor, to))
        {
            return (PaymentOutcome.NotAllowed, null, 0);
        }
        var debt = view.Settlement.DebtBetween(fromId, toId);
        if (debt == 0)
        {
            return (PaymentOutcome.NoDebt, null, 0);
        }
        if (amount > debt)
        {
            return (PaymentOutcome.TooMuch, null, debt);
        }
        if (await db.Payments.CountAsync(p => p.GroupId == actor.GroupId && p.DeletedAt == null, cancellationToken) >= Payment.MaxPerGroup)
        {
            return (PaymentOutcome.TooMany, null, 0);
        }

        var now = Now;
        var payment = new Payment
        {
            Id = Guid.CreateVersion7(now),
            GroupId = actor.GroupId,
            FromMemberId = fromId,
            ToMemberId = toId,
            Amount = amount,
            RecordedByMemberId = actor.Id,
            RecordedAt = now,
        };
        AllowUndo(payment, actor, UndoKinds.Added, now);
        db.Payments.Add(payment);
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.PaymentRecorded, EventData(payment, from, to), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (PaymentOutcome.Done, payment, debt);
    }

    /// <summary>Apaga um pagamento marcado por engano: a dívida volta. Quem pode marcar pode apagar.</summary>
    public async Task<(PaymentOutcome Outcome, Payment? Payment)> DeleteAsync(Member actor, Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId && p.GroupId == actor.GroupId && p.DeletedAt == null, cancellationToken);
        if (payment is null)
        {
            return (PaymentOutcome.NotFound, null);
        }
        var members = await db.Members.AsNoTracking()
            .Where(m => m.Id == payment.FromMemberId || m.Id == payment.ToMemberId)
            .ToDictionaryAsync(m => m.Id, cancellationToken);
        if (!CanManage(actor, members[payment.ToMemberId]))
        {
            return (PaymentOutcome.NotAllowed, null);
        }
        var now = Now;
        payment.DeletedAt = now;
        payment.Version++;
        AllowUndo(payment, actor, UndoKinds.Deleted, now);
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.PaymentDeleted,
            EventData(payment, members[payment.FromMemberId], members[payment.ToMemberId]), now));
        return (await SaveAsync(cancellationToken), payment);
    }

    /// <summary>
    /// Desfaz a última mudança do pagamento: só quem fez, logo depois. Desfazer o apagar só vale
    /// se a dívida ainda comporta o pagamento (alguém pode ter marcado outro no lugar).
    /// </summary>
    public async Task<(PaymentOutcome Outcome, Payment? Payment)> UndoAsync(Member actor, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(actor.GroupId, cancellationToken);
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId && p.GroupId == actor.GroupId, cancellationToken);
        if (payment is null)
        {
            return (PaymentOutcome.NotFound, null);
        }
        if (payment.UndoKind is null || payment.UndoMemberId != actor.Id)
        {
            return (PaymentOutcome.NotYourChange, null);
        }
        var now = Now;
        if (payment.UndoUntil < now)
        {
            return (PaymentOutcome.UndoExpired, null);
        }
        var members = await db.Members.AsNoTracking()
            .Where(m => m.Id == payment.FromMemberId || m.Id == payment.ToMemberId)
            .ToDictionaryAsync(m => m.Id, cancellationToken);

        var undone = payment.UndoKind;
        if (undone == UndoKinds.Added)
        {
            db.Payments.Remove(payment);
        }
        else
        {
            var view = await LoadAsync(actor.Group, cancellationToken);
            if (payment.Amount > view.Settlement.DebtBetween(payment.FromMemberId, payment.ToMemberId))
            {
                return (PaymentOutcome.TooMuch, null);
            }
            payment.DeletedAt = null;
            payment.Version++;
        }
        payment.UndoKind = null;
        payment.UndoMemberId = null;
        payment.UndoUntil = null;
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.PaymentUndone, new
        {
            paymentId = payment.Id,
            fromId = payment.FromMemberId,
            from = members[payment.FromMemberId].Name,
            toId = payment.ToMemberId,
            to = members[payment.ToMemberId].Name,
            amount = payment.Amount,
            undone,
        }, now));
        var outcome = await SaveAsync(cancellationToken);
        if (outcome == PaymentOutcome.Done)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        return (outcome, outcome == PaymentOutcome.Done && undone != UndoKinds.Added ? payment : null);
    }

    /// <summary>Liga ou desliga a simplificação das dívidas (só admin, decisão de 21/11/2026).</summary>
    public async Task<SettingOutcome> SetSimplifyAsync(Member actor, bool enabled, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return SettingOutcome.NotAdmin;
        }
        if (actor.Group.SimplifyDebts == enabled)
        {
            return SettingOutcome.Done;
        }
        actor.Group.SimplifyDebts = enabled;
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.SimplifyChanged, new { enabled }, Now));
        await db.SaveChangesAsync(cancellationToken);
        return SettingOutcome.Done;
    }

    /// <summary>
    /// Encerra o Racha rápido com dívidas faltando (só admin, rodada 2c). As dívidas continuam
    /// valendo: dá para marcar o que for pago depois, e lançar outra conta reabre o racha.
    /// </summary>
    public async Task<SettingOutcome> CloseAsync(Member actor, CancellationToken cancellationToken)
    {
        if (!actor.IsAdmin)
        {
            return SettingOutcome.NotAdmin;
        }
        var group = actor.Group;
        if (group.Kind != GroupKind.Quick)
        {
            return SettingOutcome.NotQuick;
        }
        var view = await LoadAsync(group, cancellationToken);
        if (!view.Settlement.HasExpenses)
        {
            return SettingOutcome.NoExpenses;
        }
        if (view.Settlement.Debts.Count == 0)
        {
            return SettingOutcome.Settled;
        }
        if (view.HasOpenTab)
        {
            return SettingOutcome.TabOpen;
        }
        if (group.ClosedAt is not null)
        {
            return SettingOutcome.Done;
        }
        var now = Now;
        group.ClosedAt = now;
        db.GroupEvents.Add(GroupEvent.Of(group.Id, actor.Id, GroupEventTypes.Closed, new { pending = view.Settlement.Pending }, now));
        await db.SaveChangesAsync(cancellationToken);
        return SettingOutcome.Done;
    }

    // Trava a linha do racha até o fim da transação: quem chega depois espera e confere a dívida
    // já com o pagamento de quem chegou antes
    private Task<int> LockAsync(Guid groupId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM groups WHERE id = {groupId} FOR UPDATE", cancellationToken);

    private async Task<PaymentOutcome> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return PaymentOutcome.Done;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Outra pessoa apagou (ou desfez) o mesmo pagamento no mesmo instante
            db.ChangeTracker.Clear();
            return PaymentOutcome.NotFound;
        }
    }

    private static void AllowUndo(Payment payment, Member actor, string kind, DateTimeOffset now)
    {
        payment.UndoKind = kind;
        payment.UndoMemberId = actor.Id;
        payment.UndoUntil = now + ExpenseService.UndoWindow;
    }

    private static object EventData(Payment payment, Member from, Member to) => new
    {
        paymentId = payment.Id,
        fromId = from.Id,
        from = from.Name,
        toId = to.Id,
        to = to.Name,
        amount = payment.Amount,
    };

    private static Transfer TransferOf(Payment payment) => new(payment.FromMemberId, payment.ToMemberId, payment.Amount);

    // A ordem da lista do racha, a mesma das telas (o nome, e o identificador para nunca empatar)
    private static List<Member> Ordered(IEnumerable<Member> members) =>
        [.. members.OrderBy(m => m.NameKey, StringComparer.Ordinal).ThenBy(m => m.Id)];

    private IQueryable<SharedRow> SharesOf(List<Guid> groupIds) =>
        from share in db.ExpenseShares
        join expense in db.Expenses on share.ExpenseId equals expense.Id
        where groupIds.Contains(expense.GroupId) && expense.DeletedAt == null
        select new SharedRow(expense.GroupId, new ShareRow(share.ExpenseId, share.MemberId, share.Paid, share.Total));

    private sealed record SharedRow(Guid GroupId, ShareRow Row);
}
