using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Data;
using Racha.Api.Expenses;
using Racha.Api.Groups;

namespace Racha.Api.Tabs;

public enum TabOutcome
{
    Done,
    NotFound,

    /// <summary>A comanda é só do Racha rápido.</summary>
    NotQuick,

    /// <summary>O pedido mudou depois que a pessoa abriu (a versão não bate).</summary>
    Changed,
    TooMany,
    NotYourChange,
    UndoExpired,

    /// <summary>Desfazer traria de volta alguém que já saiu da lista do racha.</summary>
    MemberGone,

    /// <summary>Fechar a conta sem nenhum pedido.</summary>
    Empty,

    /// <summary>O racha já tem o máximo de contas.</summary>
    TooManyExpenses,
}

/// <summary>Um pedido como a pessoa digitou, já conferido.</summary>
public sealed record OrderInput(string? Description, long Amount, IReadOnlyList<Guid> Consumers);

/// <summary>Um pedido que a pessoa viu na tela ao fechar a conta, com a versão que viu.</summary>
public sealed record OrderRef(Guid Id, int Version);

/// <summary>
/// A comanda aberta (decisões de 03/12/2026): qualquer pessoa do racha anota, muda, tira e fecha
/// a conta; cada mudança entra no histórico, com "Desfazer" para quem fez. Anotar e fechar
/// travam a linha do racha, para um pedido anotado no meio de um fechamento não se perder: ele
/// fica na comanda.
/// </summary>
public sealed class TabService(RachaDbContext db, ExpenseService expenses, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public DateTimeOffset Now => time.GetUtcNow();

    /// <summary>Os pedidos na comanda, na ordem em que foram anotados.</summary>
    public Task<List<TabOrder>> ListAsync(Guid groupId, CancellationToken cancellationToken) =>
        Open(groupId).AsNoTracking().Include(o => o.Consumers)
            .OrderBy(o => o.CreatedAt).ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);

    public bool CanUndo(Member member, TabOrder order) =>
        order.UndoKind is not null && order.UndoMemberId == member.Id && order.UndoUntil >= Now;

    /// <summary>Anota um pedido. O primeiro pedido abre a comanda (e reabre um Racha rápido encerrado).</summary>
    public async Task<(TabOutcome, TabOrder?)> AddAsync(Member actor, OrderInput input, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        if (actor.Group.Kind != GroupKind.Quick)
        {
            return (TabOutcome.NotQuick, null);
        }
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(actor.GroupId, cancellationToken);
        var count = await Open(actor.GroupId).CountAsync(cancellationToken);
        if (count >= TabOrder.MaxPerTab)
        {
            return (TabOutcome.TooMany, null);
        }
        var now = Now;
        if (count == 0)
        {
            // Gravado antes do pedido, para vir antes no histórico (que segue a ordem de gravação)
            db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.TabOpened, new { }, now));
            await db.SaveChangesAsync(cancellationToken);
        }
        var order = new TabOrder { Id = Guid.CreateVersion7(now), GroupId = actor.GroupId, CreatedByMemberId = actor.Id, CreatedAt = now };
        Apply(order, input);
        order.UpdatedAt = now;
        AllowUndo(order, actor, UndoKinds.Added, null, now);
        db.TabOrders.Add(order);
        // Anotar num Racha rápido encerrado reabre o racha, como lançar outra conta
        actor.Group.ClosedAt = null;
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.OrderAdded, new
        {
            orderId = order.Id,
            description = order.Description,
            amount = order.Amount,
            consumers = Names(input.Consumers, members),
        }, now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (TabOutcome.Done, order);
    }

    /// <summary>Muda um pedido (qualquer pessoa do racha), se a pessoa viu a versão atual.</summary>
    public async Task<(TabOutcome, TabOrder?)> UpdateAsync(
        Member actor, Guid orderId, int version, OrderInput input, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        var order = await FindOpenAsync(actor.GroupId, orderId, cancellationToken);
        if (order is null)
        {
            return (TabOutcome.NotFound, null);
        }
        if (order.Version != version)
        {
            return (TabOutcome.Changed, null);
        }
        var before = StateOf(order);
        var changes = Changes(before, input, members);
        if (changes.Count == 0)
        {
            return (TabOutcome.Done, order);
        }
        var now = Now;
        Apply(order, input);
        order.Version++;
        order.UpdatedAt = now;
        AllowUndo(order, actor, UndoKinds.Changed, before, now);
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.OrderChanged, new
        {
            orderId = order.Id,
            description = before.Description,
            changes,
        }, now));
        var outcome = await SaveAsync(cancellationToken);
        return (outcome, outcome == TabOutcome.Done ? order : null);
    }

    /// <summary>Tira um pedido da comanda (qualquer pessoa do racha). Dá para desfazer.</summary>
    public async Task<(TabOutcome, TabOrder?)> RemoveAsync(Member actor, Guid orderId, int version, CancellationToken cancellationToken)
    {
        var order = await FindOpenAsync(actor.GroupId, orderId, cancellationToken);
        if (order is null)
        {
            return (TabOutcome.NotFound, null);
        }
        if (order.Version != version)
        {
            return (TabOutcome.Changed, null);
        }
        var now = Now;
        order.DeletedAt = now;
        order.Version++;
        AllowUndo(order, actor, UndoKinds.Deleted, null, now);
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.OrderRemoved, new
        {
            orderId = order.Id,
            description = order.Description,
            amount = order.Amount,
        }, now));
        var outcome = await SaveAsync(cancellationToken);
        return (outcome, outcome == TabOutcome.Done ? order : null);
    }

    /// <summary>Desfaz a última mudança do pedido: só quem fez, logo depois, se ninguém mexeu nele desde então.</summary>
    public async Task<(TabOutcome, TabOrder?)> UndoAsync(Member actor, Guid orderId, int version, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        var order = await db.TabOrders.Include(o => o.Consumers)
            .SingleOrDefaultAsync(o => o.Id == orderId && o.GroupId == actor.GroupId && o.ClosedExpenseId == null, cancellationToken);
        if (order is null)
        {
            return (TabOutcome.NotFound, null);
        }
        if (order.UndoKind is null || order.UndoMemberId != actor.Id)
        {
            return (TabOutcome.NotYourChange, null);
        }
        if (order.Version != version)
        {
            return (TabOutcome.Changed, null);
        }
        var now = Now;
        if (order.UndoUntil < now)
        {
            return (TabOutcome.UndoExpired, null);
        }
        var undone = order.UndoKind;
        switch (undone)
        {
            case UndoKinds.Added:
                db.TabOrders.Remove(order);
                break;
            case UndoKinds.Deleted:
                order.DeletedAt = null;
                break;
            default:
                var before = JsonSerializer.Deserialize<OrderInput>(order.UndoSnapshot!, Json)!;
                var inGroup = members.Select(m => m.Id).ToHashSet();
                if (before.Consumers.Any(id => !inGroup.Contains(id)))
                {
                    return (TabOutcome.MemberGone, null);
                }
                Apply(order, before);
                order.UpdatedAt = now;
                break;
        }
        order.Version++;
        order.UndoKind = null;
        order.UndoMemberId = null;
        order.UndoUntil = null;
        order.UndoSnapshot = null;
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.OrderUndone, new
        {
            orderId = order.Id,
            description = order.Description,
            amount = order.Amount,
            undone,
        }, now));
        var outcome = await SaveAsync(cancellationToken);
        return (outcome, outcome == TabOutcome.Done && undone != UndoKinds.Added ? order : null);
    }

    /// <summary>
    /// Fecha a conta: lança a conta (qualquer pessoa do racha) e tira da comanda os pedidos que
    /// a pessoa viu. Um pedido mudado ou tirado no meio faz o fechamento ser recusado (os valores
    /// da tela não valem mais); um pedido anotado no meio fica na comanda e volta em
    /// <c>Left</c>, para o aviso (decisão de 03/12/2026).
    /// </summary>
    public async Task<(TabOutcome Outcome, Expense? Expense, List<TabOrder> Left)> CloseAsync(
        Member actor, ExpenseDraft draft, IReadOnlyList<OrderRef> seen, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        if (actor.Group.Kind != GroupKind.Quick)
        {
            return (TabOutcome.NotQuick, null, []);
        }
        if (seen.Count == 0)
        {
            return (TabOutcome.Empty, null, []);
        }
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(actor.GroupId, cancellationToken);
        var open = await Open(actor.GroupId).Include(o => o.Consumers).OrderBy(o => o.CreatedAt).ThenBy(o => o.Id).ToListAsync(cancellationToken);
        var byId = open.ToDictionary(o => o.Id);
        if (seen.DistinctBy(r => r.Id).Count() != seen.Count || seen.Any(r => !byId.TryGetValue(r.Id, out var o) || o.Version != r.Version))
        {
            return (TabOutcome.Changed, null, []);
        }
        var (created, expense) = await expenses.CreateAsync(actor, draft, members, cancellationToken, fromTab: seen.Count);
        if (created != ExpenseOutcome.Done)
        {
            return (TabOutcome.TooManyExpenses, null, []);
        }
        var now = Now;
        var closing = seen.Select(r => r.Id).ToHashSet();
        foreach (var order in open.Where(o => closing.Contains(o.Id)))
        {
            order.ClosedExpenseId = expense!.Id;
            order.ClosedAt = now;
            order.Version++;
            order.UndoKind = null;
            order.UndoMemberId = null;
            order.UndoUntil = null;
            order.UndoSnapshot = null;
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (TabOutcome.Done, expense, [.. open.Where(o => !closing.Contains(o.Id))]);
    }

    private IQueryable<TabOrder> Open(Guid groupId) =>
        db.TabOrders.Where(o => o.GroupId == groupId && o.DeletedAt == null && o.ClosedExpenseId == null);

    private Task<TabOrder?> FindOpenAsync(Guid groupId, Guid orderId, CancellationToken cancellationToken) =>
        Open(groupId).Include(o => o.Consumers).SingleOrDefaultAsync(o => o.Id == orderId, cancellationToken);

    // Trava a linha do racha até o fim da transação: anotar e fechar a conta não se atropelam
    private Task<int> LockAsync(Guid groupId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM groups WHERE id = {groupId} FOR UPDATE", cancellationToken);

    // Duas mudanças ao mesmo tempo no mesmo pedido: a versão é conferida na gravação, e só a primeira passa
    private async Task<TabOutcome> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return TabOutcome.Done;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return TabOutcome.Changed;
        }
    }

    private static void AllowUndo(TabOrder order, Member actor, string kind, OrderInput? before, DateTimeOffset now)
    {
        order.UndoKind = kind;
        order.UndoMemberId = actor.Id;
        order.UndoUntil = now + ExpenseService.UndoWindow;
        order.UndoSnapshot = before is null ? null : JsonSerializer.Serialize(before, Json);
    }

    private static OrderInput StateOf(TabOrder order) =>
        new(order.Description, order.Amount, [.. order.Consumers.OrderBy(c => c.Position).Select(c => c.MemberId)]);

    // Põe o que foi digitado no pedido; quem pediu é trocado inteiro
    private static void Apply(TabOrder order, OrderInput input)
    {
        order.Description = input.Description;
        order.Amount = input.Amount;
        var wanted = input.Consumers.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        order.Consumers.RemoveAll(c => !wanted.ContainsKey(c.MemberId));
        var current = order.Consumers.ToDictionary(c => c.MemberId);
        foreach (var (id, position) in wanted)
        {
            if (!current.TryGetValue(id, out var row))
            {
                row = new TabOrderConsumer { OrderId = order.Id, MemberId = id };
                order.Consumers.Add(row);
            }
            row.Position = position;
        }
    }

    // O que mudou, para a linha do histórico ("Bia mudou o Balde: R$ 45,00 → R$ 50,00")
    private static List<object> Changes(OrderInput before, OrderInput after, IReadOnlyList<Member> members)
    {
        var changes = new List<object>();
        if (before.Description != after.Description)
        {
            changes.Add(new { field = "description", from = before.Description, to = after.Description });
        }
        if (before.Amount != after.Amount)
        {
            changes.Add(new { field = "amount", from = before.Amount, to = after.Amount });
        }
        if (!before.Consumers.ToHashSet().SetEquals(after.Consumers))
        {
            changes.Add(new { field = "consumers", to = Names(after.Consumers, members) });
        }
        return changes;
    }

    private static List<string?> Names(IReadOnlyList<Guid> ids, IReadOnlyList<Member> members)
    {
        var names = members.ToDictionary(m => m.Id, m => m.Name);
        return [.. ids.Select(id => names.GetValueOrDefault(id))];
    }
}
