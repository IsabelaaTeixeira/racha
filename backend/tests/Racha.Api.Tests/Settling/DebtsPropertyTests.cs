using Racha.Api.Settling;

namespace Racha.Api.Tests.Settling;

/// <summary>
/// Quem paga para quem, contra milhares de rachas sorteados (sementes fixas, como nos testes do
/// motor das contas). As regras que nunca podem quebrar: as dívidas acertam o saldo de todo
/// mundo, sem centavo a mais nem a menos; a simplificação faz no máximo uma transferência a menos
/// que o número de pessoas com saldo, e ninguém paga e recebe ao mesmo tempo; sem ela, há no
/// máximo uma dívida entre cada duas pessoas.
/// </summary>
public sealed class DebtsPropertyTests
{
    private const int Cases = 3000;

    [Fact]
    public void A_simplificacao_acerta_todo_mundo_com_poucas_transferencias()
    {
        var random = new Random(11);
        for (var n = 0; n < Cases; n++)
        {
            var racha = Racha.Draw(random);
            var transfers = Debts.Simplify(racha.Balances, racha.Order);

            AssertSettles(racha.Balances, transfers);
            var withBalance = racha.Balances.Count(b => b.Value != 0);
            Assert.True(transfers.Count <= Math.Max(0, withBalance - 1), "No máximo uma transferência a menos que as pessoas com saldo.");
            Assert.Empty(transfers.Select(t => t.From).Intersect(transfers.Select(t => t.To)));
            Assert.Equal(transfers, Debts.Simplify(racha.Balances, racha.Order));
        }
    }

    [Fact]
    public void Sem_simplificacao_as_dividas_tambem_acertam_todo_mundo()
    {
        var random = new Random(12);
        for (var n = 0; n < Cases; n++)
        {
            var racha = Racha.Draw(random);
            var transfers = Debts.Direct(racha.Expenses, racha.Payments, racha.Order);

            AssertSettles(racha.Balances, transfers);
            var pairs = transfers.Select(t => t.From.CompareTo(t.To) < 0 ? (t.From, t.To) : (t.To, t.From)).ToList();
            Assert.Equal(pairs.Count, pairs.Distinct().Count());
        }
    }

    [Fact]
    public void So_e_juntada_a_divida_que_nao_e_a_mesma_de_sem_simplificar()
    {
        var random = new Random(13);
        for (var n = 0; n < Cases; n++)
        {
            var racha = Racha.Draw(random);
            var direct = Debts.Direct(racha.Expenses, racha.Payments, racha.Order).ToDictionary(t => (t.From, t.To), t => t.Amount);
            var debts = Debts.Of(simplify: true, racha.Balances, racha.Expenses, racha.Payments, racha.Order);

            Assert.All(debts, d => Assert.Equal(direct.GetValueOrDefault((d.From, d.To)) != d.Amount, d.Merged));
        }
    }

    // Pagar cada dívida zera o saldo de todo mundo, e toda dívida tem valor
    private static void AssertSettles(IReadOnlyDictionary<Guid, long> balances, IEnumerable<Transfer> transfers)
    {
        var left = balances.ToDictionary();
        foreach (var transfer in transfers)
        {
            Assert.True(transfer.Amount > 0, "Toda dívida tem valor.");
            Assert.NotEqual(transfer.From, transfer.To);
            left[transfer.From] = left.GetValueOrDefault(transfer.From) + transfer.Amount;
            left[transfer.To] = left.GetValueOrDefault(transfer.To) - transfer.Amount;
        }
        Assert.All(left, b => Assert.Equal(0, b.Value));
    }

    /// <summary>Um racha sorteado: contas (o saldo de cada pessoa em cada uma) e pagamentos.</summary>
    private sealed record Racha(
        Guid[] Order, IReadOnlyList<IReadOnlyDictionary<Guid, long>> Expenses, IReadOnlyList<Transfer> Payments, IReadOnlyDictionary<Guid, long> Balances)
    {
        public static Racha Draw(Random random)
        {
            var people = Enumerable.Range(0, random.Next(4) == 0 ? random.Next(2, 51) : random.Next(2, 8)).Select(_ => Id(random)).ToArray();
            var expenses = Enumerable.Range(0, random.Next(1, 8)).Select(_ => Expense(random, people)).ToList();
            var balances = people.ToDictionary(p => p, p => expenses.Sum(e => e.GetValueOrDefault(p)));
            // Pagamentos: a maioria abate uma dívida de verdade (inteira ou em parte); alguns passam
            // dela, como quando uma conta muda depois de alguém pagar
            var payments = new List<Transfer>();
            for (var i = random.Next(4); i > 0; i--)
            {
                var debts = Debts.Simplify(balances, people);
                if (debts.Count == 0)
                {
                    break;
                }
                var debt = debts[random.Next(debts.Count)];
                var amount = random.Next(5) == 0 ? debt.Amount + random.NextInt64(1, 5000) : random.NextInt64(1, debt.Amount + 1);
                payments.Add(debt with { Amount = amount });
                balances[debt.From] += amount;
                balances[debt.To] -= amount;
            }
            // A ordem da lista não precisa ser a de criação
            return new Racha([.. people.OrderBy(_ => random.Next())], expenses, payments, balances);
        }

        // Uma conta: algumas pessoas pagaram, algumas consumiram; o saldo de cada uma é a diferença
        private static Dictionary<Guid, long> Expense(Random random, Guid[] people)
        {
            var total = random.Next(3) == 0 ? random.NextInt64(1, 100_000_000) : random.NextInt64(1, 50_000);
            var paid = Cut(random, total, Some(random, people));
            var consumed = Cut(random, total, Some(random, people));
            return people.Where(p => paid.ContainsKey(p) || consumed.ContainsKey(p))
                .ToDictionary(p => p, p => paid.GetValueOrDefault(p) - consumed.GetValueOrDefault(p));
        }

        private static Guid[] Some(Random random, Guid[] people)
        {
            var some = people.Where(_ => random.Next(2) == 0).ToArray();
            return some.Length > 0 ? some : [people[random.Next(people.Length)]];
        }

        private static Dictionary<Guid, long> Cut(Random random, long total, Guid[] people)
        {
            var weights = people.Select(_ => random.NextInt64(1, 1000)).ToArray();
            var sum = weights.Sum();
            var parts = weights.Select(w => total * w / sum).ToArray();
            parts[0] += total - parts.Sum();
            return people.Select((p, i) => (p, parts[i])).ToDictionary(x => x.p, x => x.Item2);
        }

        // Os ids também saem da semente, para o mesmo racha se repetir em toda execução
        private static Guid Id(Random random)
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        }
    }
}
