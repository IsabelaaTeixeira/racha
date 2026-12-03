using Racha.Api.Groups;

namespace Racha.Api.Settling;

/// <summary>A parte de uma pessoa numa conta: quanto pagou e quanto consumiu (com a taxa).</summary>
public sealed record ShareRow(Guid ExpenseId, Guid MemberId, long Paid, long Consumed);

/// <summary>
/// As contas de uma pessoa no racha: quanto pagou e consumiu nas contas, e quanto mandou e
/// recebeu em pagamentos marcados. <see cref="Balance"/> positivo, ela recebe; negativo, deve.
/// </summary>
public sealed record MemberBalance(Guid MemberId, long Paid, long Consumed, long Sent, long Received)
{
    public long Balance => Paid - Consumed + Sent - Received;
}

/// <summary>Em que pé está o acerto de um racha.</summary>
public static class SettlementStatus
{
    /// <summary>Falta acertar (ou ainda não tem contas). O Racha fixo fica sempre aberto.</summary>
    public const string Open = "open";

    /// <summary>Racha rápido com contas e tudo pago: ele se encerra sozinho.</summary>
    public const string Settled = "settled";

    /// <summary>Racha rápido que um admin encerrou com dívidas faltando.</summary>
    public const string ClosedWithPending = "closedWithPending";
}

/// <summary>O acerto de um racha: o saldo de cada pessoa e as dívidas que faltam.</summary>
public sealed class Settlement
{
    public required IReadOnlyList<MemberBalance> Balances { get; init; }
    public required IReadOnlyList<Debt> Debts { get; init; }
    public required bool HasExpenses { get; init; }

    /// <summary>Quanto falta acertar no racha, somando as dívidas.</summary>
    public long Pending => Debts.Sum(d => d.Amount);

    /// <summary>Quanto <paramref name="from"/> deve a <paramref name="to"/> agora (0 se não deve).</summary>
    public long DebtBetween(Guid from, Guid to) => Debts.Where(d => d.From == from && d.To == to).Sum(d => d.Amount);

    /// <summary>
    /// Em que pé está o racha: o rápido se encerra sozinho quando tudo é pago, ou quando um admin
    /// encerra com pendência; o fixo nunca se encerra (decisões da rodada 2c).
    /// </summary>
    /// <param name="openTab">Se o racha tem a comanda aberta: aí ele não se encerra (decisão do protótipo).</param>
    public string StatusOf(Group group, bool openTab = false) => StatusOf(group.Kind, group.ClosedAt, openTab);

    public string StatusOf(GroupKind kind, DateTimeOffset? closedAt, bool openTab = false)
    {
        if (kind != GroupKind.Quick || !HasExpenses || openTab)
        {
            return SettlementStatus.Open;
        }
        if (Debts.Count == 0)
        {
            return SettlementStatus.Settled;
        }
        return closedAt is null ? SettlementStatus.Open : SettlementStatus.ClosedWithPending;
    }

    /// <param name="order">As pessoas do racha, na ordem da lista (desempata as dívidas de mesmo valor).</param>
    public static Settlement Compute(bool simplify, IReadOnlyList<Guid> order, IReadOnlyList<ShareRow> shares, IReadOnlyList<Transfer> payments)
    {
        var people = order.ToList();
        foreach (var id in shares.Select(s => s.MemberId).Concat(payments.SelectMany(p => new[] { p.From, p.To })))
        {
            if (!people.Contains(id))
            {
                people.Add(id);
            }
        }
        var paid = shares.GroupBy(s => s.MemberId).ToDictionary(g => g.Key, g => g.Sum(s => s.Paid));
        var consumed = shares.GroupBy(s => s.MemberId).ToDictionary(g => g.Key, g => g.Sum(s => s.Consumed));
        var sent = payments.GroupBy(p => p.From).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var received = payments.GroupBy(p => p.To).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var balances = people
            .Select(id => new MemberBalance(id, paid.GetValueOrDefault(id), consumed.GetValueOrDefault(id), sent.GetValueOrDefault(id), received.GetValueOrDefault(id)))
            .ToList();
        IReadOnlyList<IReadOnlyDictionary<Guid, long>> expenses = [.. shares
            .GroupBy(s => s.ExpenseId)
            .Select(g => (IReadOnlyDictionary<Guid, long>)g.ToDictionary(s => s.MemberId, s => s.Paid - s.Consumed))];
        var debts = global::Racha.Api.Settling.Debts.Of(simplify, balances.ToDictionary(b => b.MemberId, b => b.Balance), expenses, payments, people);
        return new Settlement { Balances = balances, Debts = debts, HasExpenses = expenses.Count > 0 };
    }
}
