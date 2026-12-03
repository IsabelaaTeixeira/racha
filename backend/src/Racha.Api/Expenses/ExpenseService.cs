using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Data;
using Racha.Api.Groups;

namespace Racha.Api.Expenses;

public enum ExpenseOutcome
{
    Done,
    NotFound,

    /// <summary>Só quem lançou ou um admin edita e apaga.</summary>
    NotAllowed,

    /// <summary>A conta mudou depois que a pessoa abriu (a versão não bate).</summary>
    Changed,
    TooMany,

    /// <summary>Desfazer uma mudança de outra pessoa (ou uma conta sem mudança para desfazer).</summary>
    NotYourChange,
    UndoExpired,

    /// <summary>Desfazer traria de volta alguém que já saiu da lista do racha.</summary>
    MemberGone,
}

/// <summary>
/// As contas de um racha. Toda mudança entra no histórico, na mesma gravação que a mudança, e
/// quem fez pode desfazer logo depois (enquanto o aviso aparece, decisão de 20/11/2026).
/// </summary>
public sealed class ExpenseService(RachaDbContext db, TimeProvider time)
{
    /// <summary>
    /// Até quando dá para desfazer. O aviso some antes (alguns segundos, ou ao sair da tela); a
    /// API aceita um pouco mais, para um aviso aberto ainda funcionar.
    /// </summary>
    public static readonly TimeSpan UndoWindow = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>O dia de hoje em UTC.</summary>
    public DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public DateTimeOffset Now => time.GetUtcNow();

    public Task<List<Member>> MembersAsync(Guid groupId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking().Where(m => m.GroupId == groupId).ToListAsync(cancellationToken);

    /// <summary>As contas do racha, da mais recente para a mais antiga.</summary>
    public Task<List<Expense>> ListAsync(Guid groupId, CancellationToken cancellationToken) =>
        db.Expenses.AsNoTracking().Include(e => e.Shares)
            .Where(e => e.GroupId == groupId && e.DeletedAt == null)
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .ToListAsync(cancellationToken);

    /// <summary>Uma conta do racha (não apagada), ou null.</summary>
    public Task<Expense?> FindAsync(Guid groupId, Guid expenseId, CancellationToken cancellationToken) =>
        db.Expenses.Include(e => e.Shares).SingleOrDefaultAsync(e => e.Id == expenseId && e.GroupId == groupId && e.DeletedAt == null, cancellationToken);

    public static bool CanEdit(Member member, Expense expense) => member.IsAdmin || expense.CreatedByMemberId == member.Id;

    public bool CanUndo(Member member, Expense expense) =>
        expense.UndoKind is not null && expense.UndoMemberId == member.Id && expense.UndoUntil >= Now;

    public static SplitInput SplitOf(Expense expense) => JsonSerializer.Deserialize<SplitInput>(expense.Split, Json)!;

    public static PaymentInput PaymentOf(Expense expense) => JsonSerializer.Deserialize<PaymentInput>(expense.Payment, Json)!;

    /// <summary>Lança uma conta (qualquer pessoa do racha).</summary>
    /// <param name="fromTab">
    /// Quantos pedidos da comanda viraram esta conta, quando ela fecha a comanda. O histórico
    /// registra o fechamento no lugar do lançamento.
    /// </param>
    public async Task<(ExpenseOutcome, Expense?)> CreateAsync(
        Member actor, ExpenseDraft draft, IReadOnlyList<Member> members, CancellationToken cancellationToken, int? fromTab = null)
    {
        if (await db.Expenses.CountAsync(e => e.GroupId == actor.GroupId && e.DeletedAt == null, cancellationToken) >= Expense.MaxPerGroup)
        {
            return (ExpenseOutcome.TooMany, null);
        }
        var now = Now;
        var expense = new Expense
        {
            Id = Guid.CreateVersion7(now),
            GroupId = actor.GroupId,
            Description = draft.Description,
            Split = "{}",
            Payment = "{}",
            CreatedByMemberId = actor.Id,
            CreatedAt = now,
        };
        Apply(expense, StateOf(draft));
        AllowUndo(expense, actor, UndoKinds.Added, null, now);
        db.Expenses.Add(expense);
        // Lançar outra conta num Racha rápido encerrado reabre o racha (decisão de 21/11/2026)
        actor.Group.ClosedAt = null;
        object data = fromTab is null
            ? new { expenseId = expense.Id, description = expense.Description, total = expense.Total, payers = PayerNames(expense, members) }
            : new { expenseId = expense.Id, description = expense.Description, total = expense.Total, payers = PayerNames(expense, members), orders = fromTab };
        db.GroupEvents.Add(GroupEvent.Of(
            actor.GroupId, actor.Id, fromTab is null ? GroupEventTypes.ExpenseAdded : GroupEventTypes.TabClosed, data, now));
        await db.SaveChangesAsync(cancellationToken);
        return (ExpenseOutcome.Done, expense);
    }

    /// <summary>
    /// Edita uma conta, se a pessoa viu a versão atual. O histórico guarda o que mudou; os
    /// valores de cada pessoa ficam só na conta (decisão de 20/11/2026).
    /// </summary>
    public async Task<ExpenseOutcome> UpdateAsync(
        Member actor, Expense expense, int version, ExpenseDraft draft, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        if (!CanEdit(actor, expense))
        {
            return ExpenseOutcome.NotAllowed;
        }
        if (expense.Version != version)
        {
            return ExpenseOutcome.Changed;
        }
        var before = StateOf(expense);
        var after = StateOf(draft);
        var changes = Changes(before, after, members);
        if (changes.Count == 0)
        {
            return ExpenseOutcome.Done;
        }

        var now = Now;
        Apply(expense, after);
        expense.Version++;
        expense.UpdatedAt = now;
        AllowUndo(expense, actor, UndoKinds.Changed, before, now);
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.ExpenseChanged, new
        {
            expenseId = expense.Id,
            description = before.Description,
            changes,
        }, now));
        return await SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Apaga uma conta. Ela fica guardada só enquanto dá para desfazer; o histórico guarda o
    /// valor e a parte de cada pessoa, para dar para lançar de novo.
    /// </summary>
    public async Task<ExpenseOutcome> DeleteAsync(Member actor, Expense expense, int version, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        if (!CanEdit(actor, expense))
        {
            return ExpenseOutcome.NotAllowed;
        }
        if (expense.Version != version)
        {
            return ExpenseOutcome.Changed;
        }
        var now = Now;
        var names = members.ToDictionary(m => m.Id, m => m.Name);
        expense.DeletedAt = now;
        expense.Version++;
        AllowUndo(expense, actor, UndoKinds.Deleted, null, now);
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.ExpenseDeleted, new
        {
            expenseId = expense.Id,
            description = expense.Description,
            date = expense.Date,
            total = expense.Total,
            shares = expense.Shares.OrderBy(s => s.Position).Select(s => new
            {
                memberId = s.MemberId,
                name = names.GetValueOrDefault(s.MemberId),
                total = s.Total,
                paid = s.Paid,
            }),
        }, now));
        return await SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Desfaz a última mudança da conta: só quem fez, logo depois e se ninguém mexeu na conta
    /// desde então. O desfazer também entra no histórico.
    /// </summary>
    public async Task<(ExpenseOutcome, Expense?)> UndoAsync(Member actor, Guid expenseId, int version, IReadOnlyList<Member> members, CancellationToken cancellationToken)
    {
        // A conta apagada também conta: desfazer traz ela de volta
        var expense = await db.Expenses.Include(e => e.Shares).SingleOrDefaultAsync(e => e.Id == expenseId && e.GroupId == actor.GroupId, cancellationToken);
        if (expense is null)
        {
            return (ExpenseOutcome.NotFound, null);
        }
        if (expense.UndoKind is null || expense.UndoMemberId != actor.Id)
        {
            return (ExpenseOutcome.NotYourChange, null);
        }
        if (expense.Version != version)
        {
            return (ExpenseOutcome.Changed, null);
        }
        var now = Now;
        if (expense.UndoUntil < now)
        {
            return (ExpenseOutcome.UndoExpired, null);
        }

        var undone = expense.UndoKind;
        switch (undone)
        {
            case UndoKinds.Added:
                // Uma conta que fechou a comanda: desfazer devolve os pedidos para a comanda
                foreach (var order in await db.TabOrders.Where(o => o.ClosedExpenseId == expense.Id).ToListAsync(cancellationToken))
                {
                    order.ClosedExpenseId = null;
                    order.ClosedAt = null;
                    order.Version++;
                }
                db.Expenses.Remove(expense);
                break;
            case UndoKinds.Deleted:
                expense.DeletedAt = null;
                break;
            default:
                var before = JsonSerializer.Deserialize<ExpenseState>(expense.UndoSnapshot!, Json)!;
                var inGroup = members.Select(m => m.Id).ToHashSet();
                if (before.Shares.Any(s => !inGroup.Contains(s.MemberId)))
                {
                    return (ExpenseOutcome.MemberGone, null);
                }
                Apply(expense, before);
                expense.UpdatedAt = now;
                break;
        }
        expense.Version++;
        expense.UndoKind = null;
        expense.UndoMemberId = null;
        expense.UndoUntil = null;
        expense.UndoSnapshot = null;
        db.GroupEvents.Add(GroupEvent.Of(actor.GroupId, actor.Id, GroupEventTypes.ExpenseUndone, new
        {
            expenseId = expense.Id,
            description = expense.Description,
            undone,
        }, now));
        var outcome = await SaveAsync(cancellationToken);
        return (outcome, outcome == ExpenseOutcome.Done && undone != UndoKinds.Added ? expense : null);
    }

    // Duas mudanças ao mesmo tempo na mesma conta: a versão é conferida também na gravação, e só
    // a primeira passa
    private async Task<ExpenseOutcome> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ExpenseOutcome.Done;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ExpenseOutcome.Changed;
        }
    }

    private static void AllowUndo(Expense expense, Member actor, string kind, ExpenseState? before, DateTimeOffset now)
    {
        expense.UndoKind = kind;
        expense.UndoMemberId = actor.Id;
        expense.UndoUntil = now + UndoWindow;
        expense.UndoSnapshot = before is null ? null : JsonSerializer.Serialize(before, Json);
    }

    /// <summary>Tudo o que uma edição muda numa conta (e o que desfazer a edição traz de volta).</summary>
    private sealed record ExpenseState(
        string Description,
        DateOnly Date,
        long Subtotal,
        int ServiceFeeBasisPoints,
        long Fee,
        long Total,
        string Split,
        string Payment,
        IReadOnlyList<ShareState> Shares);

    private sealed record ShareState(Guid MemberId, int Position, long Consumption, long Fee, long Total, long Paid, int ExtraCents);

    private static ExpenseState StateOf(Expense expense) => new(
        expense.Description,
        expense.Date,
        expense.Subtotal,
        expense.ServiceFeeBasisPoints,
        expense.Fee,
        expense.Total,
        expense.Split,
        expense.Payment,
        [.. expense.Shares.OrderBy(s => s.Position).Select(s => new ShareState(s.MemberId, s.Position, s.Consumption, s.Fee, s.Total, s.Paid, s.ExtraCents))]);

    private static ExpenseState StateOf(ExpenseDraft draft) => new(
        draft.Description,
        draft.Date,
        draft.Subtotal,
        draft.ServiceFeeBasisPoints,
        draft.Result.Fee,
        draft.Result.Total,
        JsonSerializer.Serialize(draft.Split, Json),
        JsonSerializer.Serialize(draft.Payment, Json),
        [.. draft.Result.Shares.Select((s, i) => new ShareState(s.Person, i, s.Consumption, s.Fee, s.Total, s.Paid, s.ExtraCents))]);

    // Põe um estado na conta. As partes que continuam são atualizadas no lugar, e as que mudam
    // de pessoa saem ou entram (cada pessoa tem uma parte só por conta)
    private static void Apply(Expense expense, ExpenseState state)
    {
        expense.Description = state.Description;
        expense.Date = state.Date;
        expense.Subtotal = state.Subtotal;
        expense.ServiceFeeBasisPoints = state.ServiceFeeBasisPoints;
        expense.Fee = state.Fee;
        expense.Total = state.Total;
        expense.Split = state.Split;
        expense.Payment = state.Payment;
        var current = expense.Shares.ToDictionary(s => s.MemberId);
        var wanted = state.Shares.ToDictionary(s => s.MemberId);
        expense.Shares.RemoveAll(s => !wanted.ContainsKey(s.MemberId));
        foreach (var share in state.Shares)
        {
            if (!current.TryGetValue(share.MemberId, out var row))
            {
                row = new ExpenseShare { ExpenseId = expense.Id, MemberId = share.MemberId };
                expense.Shares.Add(row);
            }
            row.Position = share.Position;
            row.Consumption = share.Consumption;
            row.Fee = share.Fee;
            row.Total = share.Total;
            row.Paid = share.Paid;
            row.ExtraCents = share.ExtraCents;
        }
    }

    // O que mudou, campo a campo, para a linha do histórico (o texto é montado no site)
    private static List<object> Changes(ExpenseState before, ExpenseState after, IReadOnlyList<Member> members)
    {
        var changes = new List<object>();
        if (before.Description != after.Description)
        {
            changes.Add(new { field = "description", from = before.Description, to = after.Description });
        }
        if (before.Date != after.Date)
        {
            changes.Add(new { field = "date", from = before.Date, to = after.Date });
        }
        if (before.Total != after.Total)
        {
            changes.Add(new { field = "total", from = before.Total, to = after.Total });
        }
        if (before.ServiceFeeBasisPoints != after.ServiceFeeBasisPoints)
        {
            changes.Add(new { field = "serviceFee", from = before.ServiceFeeBasisPoints, to = after.ServiceFeeBasisPoints });
        }
        if (!SameJson(before.Split, after.Split))
        {
            var from = JsonSerializer.Deserialize<SplitInput>(before.Split, Json)!.Method;
            var to = JsonSerializer.Deserialize<SplitInput>(after.Split, Json)!.Method;
            changes.Add(new { field = "split", from, to });
        }
        if (!SameJson(before.Payment, after.Payment))
        {
            var names = members.ToDictionary(m => m.Id, m => m.Name);
            var method = JsonSerializer.Deserialize<PaymentInput>(after.Payment, Json)!.Method;
            var payers = after.Shares.Where(s => s.Paid > 0).Select(s => names.GetValueOrDefault(s.MemberId)).ToList();
            changes.Add(new { field = "payment", method, payers });
        }
        return changes;
    }

    // O banco guarda o JSON reorganizado (jsonb ordena as chaves), então o texto lido de volta
    // não bate com o recém-gerado: compara o conteúdo
    private static bool SameJson(string a, string b) => JsonNode.DeepEquals(JsonNode.Parse(a), JsonNode.Parse(b));

    private static List<string?> PayerNames(Expense expense, IReadOnlyList<Member> members)
    {
        var names = members.ToDictionary(m => m.Id, m => m.Name);
        return [.. expense.Shares.Where(s => s.Paid > 0).OrderBy(s => s.Position).Select(s => names.GetValueOrDefault(s.MemberId))];
    }
}
