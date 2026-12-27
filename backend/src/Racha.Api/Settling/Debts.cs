namespace Racha.Api.Settling;

// Quem paga para quem (M4). Como o motor das contas, não sabe nada de banco nem de telas: recebe
// o que cada conta deixou e os pagamentos marcados, e devolve as dívidas que faltam. As regras
// vêm da rodada 2c e do protótipo aprovado.

/// <summary>Um pagamento (feito ou a fazer): <see cref="From"/> paga <see cref="Amount"/> centavos para <see cref="To"/>.</summary>
public sealed record Transfer(Guid From, Guid To, long Amount);

/// <summary>Uma dívida que falta acertar.</summary>
/// <param name="Merged">
/// Se a simplificação juntou esta dívida: o valor é diferente do que a pessoa deveria direto a
/// quem recebe (é quando o app mostra "Por que esse valor?").
/// </param>
public sealed record Debt(Guid From, Guid To, long Amount, bool Merged);

public static class Debts
{
    /// <summary>
    /// A simplificação: quem deve mais paga primeiro a quem tem mais a receber, até zerar todo
    /// mundo (o jeito do protótipo). Cada passo zera pelo menos uma pessoa, então dá no máximo uma
    /// transferência a menos que o número de pessoas com saldo, e ninguém paga e recebe ao mesmo
    /// tempo. Quando duas pessoas têm o mesmo valor a receber, vai primeiro para quem já recebia
    /// direto de quem paga (<paramref name="direct"/>): o número de transferências é o mesmo, e
    /// ninguém paga a quem nunca pagou nada por ela sem precisar. O resto do empate vai pela ordem
    /// de <paramref name="order"/>.
    /// </summary>
    /// <param name="balances">O saldo de cada pessoa: positivo, recebe; negativo, deve. Precisa somar zero.</param>
    /// <param name="direct">As dívidas sem simplificar, como pares (quem deve, a quem).</param>
    public static List<Transfer> Simplify(
        IReadOnlyDictionary<Guid, long> balances, IReadOnlyList<Guid> order, IReadOnlySet<(Guid From, Guid To)>? direct = null)
    {
        if (balances.Values.Sum() != 0)
        {
            throw new ArgumentException("Os saldos precisam somar zero.", nameof(balances));
        }
        var rank = Ranks(order);
        var left = balances.Where(b => b.Value != 0).ToDictionary(b => b.Key, b => b.Value);
        var transfers = new List<Transfer>();
        while (left.Count > 0)
        {
            var debtor = left.Where(b => b.Value < 0)
                .Aggregate((best, next) => next.Value < best.Value || (next.Value == best.Value && Compare(next.Key, best.Key, rank) < 0) ? next : best);
            bool Owes(Guid creditor) => direct?.Contains((debtor.Key, creditor)) == true;
            var creditor = left.Where(b => b.Value > 0).Aggregate((best, next) =>
            {
                if (next.Value != best.Value)
                {
                    return next.Value > best.Value ? next : best;
                }
                if (Owes(next.Key) != Owes(best.Key))
                {
                    return Owes(next.Key) ? next : best;
                }
                return Compare(next.Key, best.Key, rank) < 0 ? next : best;
            });
            var amount = Math.Min(creditor.Value, -debtor.Value);
            transfers.Add(new Transfer(debtor.Key, creditor.Key, amount));
            Settle(left, debtor.Key, amount);
            Settle(left, creditor.Key, -amount);
        }
        return transfers;
    }

    private static void Settle(Dictionary<Guid, long> left, Guid person, long amount)
    {
        var balance = left[person] + amount;
        if (balance == 0)
        {
            left.Remove(person);
        }
        else
        {
            left[person] = balance;
        }
    }

    /// <summary>
    /// Sem simplificação: em cada conta, quem consumiu paga a quem pagou a conta por ela; depois,
    /// as dívidas entre as mesmas duas pessoas se compensam (se a Aline deve 30 ao Bruno e o Bruno
    /// deve 10 à Aline, fica a Aline devendo 20). Um pagamento marcado abate a dívida entre as duas;
    /// se passar dela (uma conta mudou depois), quem recebeu fica devendo a diferença.
    /// </summary>
    /// <param name="expenses">O saldo de cada pessoa em cada conta (pagou menos consumiu).</param>
    public static List<Transfer> Direct(
        IEnumerable<IReadOnlyDictionary<Guid, long>> expenses, IEnumerable<Transfer> payments, IReadOnlyList<Guid> order)
    {
        var rank = Ranks(order);
        // Uma linha por par de pessoas: positivo, a primeira (na ordem) deve à segunda
        var pairs = new Dictionary<(Guid First, Guid Second), long>();
        void Add(Guid from, Guid to, long amount)
        {
            if (Compare(from, to, rank) < 0)
            {
                pairs[(from, to)] = pairs.GetValueOrDefault((from, to)) + amount;
            }
            else
            {
                pairs[(to, from)] = pairs.GetValueOrDefault((to, from)) - amount;
            }
        }
        foreach (var expense in expenses)
        {
            foreach (var transfer in Simplify(expense, order))
            {
                Add(transfer.From, transfer.To, transfer.Amount);
            }
        }
        // Quem pagou deve menos a quem recebeu (ou passa a ter a receber de volta)
        foreach (var payment in payments)
        {
            Add(payment.To, payment.From, payment.Amount);
        }
        return [.. pairs
            .Where(p => p.Value != 0)
            .Select(p => p.Value > 0
                ? new Transfer(p.Key.First, p.Key.Second, p.Value)
                : new Transfer(p.Key.Second, p.Key.First, -p.Value))
            .OrderByDescending(t => t.Amount)
            .ThenBy(t => t.From, Comparer<Guid>.Create((a, b) => Compare(a, b, rank)))
            .ThenBy(t => t.To, Comparer<Guid>.Create((a, b) => Compare(a, b, rank)))];
    }

    /// <summary>
    /// As dívidas do racha, com ou sem simplificação. Com ela, cada dívida diz se foi juntada
    /// (o valor não é o que a pessoa deveria direto a quem recebe).
    /// </summary>
    /// <param name="balances">O saldo de cada pessoa no racha, já com os pagamentos.</param>
    public static List<Debt> Of(
        bool simplify,
        IReadOnlyDictionary<Guid, long> balances,
        IReadOnlyList<IReadOnlyDictionary<Guid, long>> expenses,
        IReadOnlyList<Transfer> payments,
        IReadOnlyList<Guid> order)
    {
        var direct = Direct(expenses, payments, order);
        if (!simplify)
        {
            return [.. direct.Select(t => new Debt(t.From, t.To, t.Amount, Merged: false))];
        }
        var directAmounts = direct.ToDictionary(t => (t.From, t.To), t => t.Amount);
        return [.. Simplify(balances, order, directAmounts.Keys.ToHashSet()).Select(t =>
            new Debt(t.From, t.To, t.Amount, Merged: directAmounts.GetValueOrDefault((t.From, t.To)) != t.Amount))];
    }

    private static Dictionary<Guid, int> Ranks(IReadOnlyList<Guid> order)
    {
        var rank = new Dictionary<Guid, int>(order.Count);
        for (var i = 0; i < order.Count; i++)
        {
            rank.TryAdd(order[i], i);
        }
        return rank;
    }

    // Pela ordem dada; quem não está nela vem depois, pelo identificador (para nunca empatar)
    private static int Compare(Guid a, Guid b, Dictionary<Guid, int> rank)
    {
        var byRank = rank.GetValueOrDefault(a, int.MaxValue).CompareTo(rank.GetValueOrDefault(b, int.MaxValue));
        return byRank != 0 ? byRank : a.CompareTo(b);
    }
}
