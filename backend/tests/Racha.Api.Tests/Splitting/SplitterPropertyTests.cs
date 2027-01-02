using System.Numerics;
using Racha.Api.Splitting;

namespace Racha.Api.Tests.Splitting;

/// <summary>
/// O motor contra milhares de contas sorteadas, em cada forma de dividir. Os sorteios usam
/// sementes fixas: toda execução testa as mesmas contas, e uma falha sempre se repete. Para
/// cada conta, as regras que nunca podem quebrar: nenhum centavo some nem aparece, ninguém fica
/// negativo, o consumo e o total de cada pessoa (já com a taxa) ficam a menos de 1 centavo da
/// conta exata e os centavos que sobram vão para as primeiras pessoas da ordem fixa.
/// </summary>
public sealed class SplitterPropertyTests
{
    private const int Cases = 3000;

    [Fact]
    public void Por_igual() => Check(1, g => g.Equal(), expense => Weights(expense, p => ((EqualSplit)expense.Split).Participants.Contains(p) ? 1 : 0), (expense, result) =>
    {
        var split = (EqualSplit)expense.Split;
        var inside = result.Shares.Where(s => split.Participants.Contains(s.Person)).ToArray();
        foreach (var cents in new[] { inside.Select(s => s.Consumption).ToArray(), inside.Select(s => s.Total).ToArray() })
        {
            Assert.True(cents.Max() - cents.Min() <= 1, "Na divisão por igual, ninguém paga mais de 1 centavo a mais.");
            Assert.True(cents.SequenceEqual(cents.OrderDescending()), "Os centavos que sobram vão para as primeiras pessoas da ordem.");
        }
        Assert.All(result.Shares.Where(s => !split.Participants.Contains(s.Person)), s => Assert.Equal(0, s.Total));
    });

    [Fact]
    public void Por_partes() => Check(2, g => g.Shares(), expense => Weights(expense, p => ((SharesSplit)expense.Split).Parts.GetValueOrDefault(p)));

    [Fact]
    public void Por_porcentagem() => Check(3, g => g.Percentages(), expense => Weights(expense, p => ((PercentagesSplit)expense.Split).BasisPoints.GetValueOrDefault(p)));

    [Fact]
    public void Por_valores() => Check(4, g => g.Amounts(), expense => Weights(expense, p => ((AmountsSplit)expense.Split).Cents.GetValueOrDefault(p)), (expense, result) =>
    {
        var cents = ((AmountsSplit)expense.Split).Cents;
        Assert.All(result.Shares, s => Assert.Equal(cents.GetValueOrDefault(s.Person), s.Consumption));
    });

    [Fact]
    public void Por_itens() => Check(5, g => g.Items(), expense =>
    {
        // A parte exata de cada item é uma fração (valor ÷ quantos consumiram). Multiplicar todas
        // pelo mesmo número, divisível por qualquer quantidade de pessoas, deixa só inteiros
        var items = ((ItemsSplit)expense.Split).Items;
        var common = Enumerable.Range(1, Splitter.MaxPeople).Aggregate(BigInteger.One, (all, n) => all * n);
        return Weights(expense, p => items.Where(i => i.Consumers.Contains(p)).Aggregate(BigInteger.Zero, (sum, i) => sum + (i.Cents * common / i.Consumers.Count)));
    });

    [Fact]
    public void Misto() => Check(6, g => g.Mixed(), expense =>
    {
        var split = (MixedSplit)expense.Split;
        var rest = expense.Subtotal - split.OwnItems.Values.Sum(items => items.Sum());
        return Weights(expense, p => split.OwnItems.TryGetValue(p, out var own) ? own.Sum() * (BigInteger)Math.Max(split.Division.Count, 1) : rest);
    }, (expense, result) =>
    {
        var own = ((MixedSplit)expense.Split).OwnItems;
        var divided = result.Shares.Where(s => !own.ContainsKey(s.Person)).Select(s => s.Total).ToArray();
        Assert.All(result.Shares.Where(s => own.ContainsKey(s.Person)), s => Assert.Equal(own[s.Person].Sum(), s.Consumption));
        if (divided.Length > 0)
        {
            Assert.True(divided.Max() - divided.Min() <= 1, "Quem divide o resto paga por igual.");
        }
    });

    [Fact]
    public void Quando_os_valores_nao_fecham_a_mensagem_diz_exatamente_quanto_falta_ou_passa()
    {
        var generator = new Generator(7);
        for (var n = 0; n < Cases; n++)
        {
            var expense = generator.Amounts();
            var cents = ((AmountsSplit)expense.Split).Cents;
            var person = expense.People[0];
            var off = generator.Between(-cents[person], Math.Min(10_000, Splitter.MaxSubtotal - cents[person]));
            if (off == 0)
            {
                continue;
            }
            var changed = new Dictionary<Guid, long>(cents) { [person] = cents[person] + off };
            var error = Splitter.Calculate(expense with { Split = new AmountsSplit(changed) }).Error!;

            Assert.Equal(off < 0 ? SplitErrorKind.AmountsShort : SplitErrorKind.AmountsOver, error.Kind);
            Assert.Equal(Math.Abs(off), error.Cents);
            Assert.Contains(Money.Format(Math.Abs(off)), error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Distribuir_sempre_fecha_a_soma_e_da_os_centavos_na_ordem()
    {
        var random = new Random(8);
        for (var n = 0; n < Cases; n++)
        {
            var weights = Enumerable.Range(0, random.Next(1, 60)).Select(_ => random.Next(4) == 0 ? 0L : random.NextInt64(1, 10_000)).ToArray();
            if (weights.All(w => w == 0))
            {
                continue;
            }
            var amount = random.NextInt64(0, 2 * Splitter.MaxSubtotal);
            var extra = new int[weights.Length];

            var parts = Splitter.Distribute(amount, [.. weights.Select(w => (Int128)w)], extra);

            Assert.Equal(amount, parts.Sum());
            Int128 sum = weights.Sum();
            for (var i = 0; i < parts.Length; i++)
            {
                var floor = (long)(amount * (Int128)weights[i] / sum);
                Assert.Equal(floor + extra[i], parts[i]);
                Assert.InRange(extra[i], 0, 1);
            }
            // Quem recebeu um centavo a mais tinha fração e vem antes, na ordem, de quem tinha
            // fração e não recebeu
            var hasFraction = weights.Select(w => amount * (Int128)w % sum != 0).ToArray();
            var lastExtra = Array.FindLastIndex(extra, e => e > 0);
            for (var i = 0; i < parts.Length; i++)
            {
                Assert.True(extra[i] == 0 || hasFraction[i], $"Centavo a mais para quem não tinha fração, na posição {i}.");
                Assert.True(i > lastExtra || !hasFraction[i] || extra[i] == 1, $"Centavo fora da ordem na posição {i}.");
            }
        }
    }

    /// <summary>
    /// Sorteia contas com a semente dada, divide cada uma e confere as regras gerais e as da
    /// forma de dividir. <paramref name="weigh"/> diz quanto da conta cabe a cada pessoa, sem
    /// passar pelo motor. A mensagem de falha traz o número da conta sorteada.
    /// </summary>
    private static void Check(int seed, Func<Generator, Expense> draw, Func<Expense, BigInteger[]> weigh, Action<Expense, SplitResult>? rules = null)
    {
        var generator = new Generator(seed);
        for (var n = 0; n < Cases; n++)
        {
            var expense = draw(generator);
            var outcome = Splitter.Calculate(expense);
            Assert.True(outcome.Succeeded, $"Conta {n} (semente {seed}): {outcome.Error?.Message}");
            var result = outcome.Result!;

            Assert.Equal(expense.People, result.Shares.Select(s => s.Person));
            Assert.Equal(expense.Subtotal, result.Subtotal);
            Assert.Equal(result.Subtotal + result.Fee, result.Total);
            Assert.Equal(result.Subtotal, result.Shares.Sum(s => s.Consumption));
            Assert.Equal(result.Fee, result.Shares.Sum(s => s.Fee));
            Assert.Equal(result.Total, result.Shares.Sum(s => s.Total));
            Assert.Equal(result.Total, result.Shares.Sum(s => s.Paid));
            Assert.All(result.Shares, s =>
            {
                Assert.True(s.Consumption >= 0 && s.Fee >= 0 && s.Paid >= 0 && s.ExtraCents >= 0, $"Conta {n}: valor negativo.");
                Assert.Equal(s.Consumption + s.Fee, s.Total);
            });

            // A taxa: arredondada ao centavo mais próximo
            Assert.True(Math.Abs((result.Fee * 10_000) - (result.Subtotal * expense.ServiceFeeBasisPoints)) <= 5_000, $"Conta {n}: taxa mal arredondada.");

            // O que cada pessoa consumiu e o total dela, já com a taxa. Conferir só as duas partes
            // não basta: um centavo a mais em cada uma deixaria o total 2 centavos acima
            var weights = weigh(expense);
            AssertNearExact(n, result.Subtotal, weights, [.. result.Shares.Select(s => s.Consumption)]);
            AssertNearExact(n, result.Total, weights, [.. result.Shares.Select(s => s.Total)]);
            var sum = weights.Aggregate(BigInteger.Add);
            Assert.Equal(weights.Zip(result.Shares, (w, s) => s.Total - (long)(result.Total * w / sum)), result.Shares.Select(s => (long)s.ExtraCents));

            // Quem pagou
            switch (expense.Payment)
            {
                case SinglePayer single:
                    Assert.All(result.Shares, s => Assert.Equal(s.Person == single.Person ? result.Total : 0, s.Paid));
                    break;
                case EachPaidOwnShare:
                    Assert.All(result.Shares, s => Assert.Equal(s.Total, s.Paid));
                    break;
                case SeveralPayers several:
                    Assert.All(result.Shares, s => Assert.Equal(several.Cents.GetValueOrDefault(s.Person), s.Paid));
                    break;
            }

            // A mesma conta dá sempre o mesmo resultado
            Assert.Equal(result.Shares, Splitter.Calculate(expense).Result!.Shares);

            rules?.Invoke(expense, result);
        }
    }

    private static BigInteger[] Weights(Expense expense, Func<Guid, BigInteger> weight) => [.. expense.People.Select(weight)];

    /// <summary>Cada parte fica a menos de 1 centavo do valor exato (valor × peso ÷ soma dos pesos).</summary>
    private static void AssertNearExact(int n, long amount, BigInteger[] weights, long[] parts)
    {
        var sum = weights.Aggregate(BigInteger.Add);
        for (var i = 0; i < weights.Length; i++)
        {
            var scaled = (parts[i] * sum) - (amount * weights[i]);
            Assert.True(
                scaled > -sum && scaled < sum,
                $"Conta {n}: a parte {i} passou de 1 centavo do valor exato. {amount} dividido por [{string.Join(", ", weights)}] deu [{string.Join(", ", parts)}].");
        }
    }

    /// <summary>Sorteia contas válidas de cada forma. Metade pequenas (como as do dia a dia), metade de qualquer tamanho.</summary>
    private sealed class Generator(int seed)
    {
        private readonly Random random = new(seed);

        public long Between(long min, long max) => random.NextInt64(min, max + 1);

        private bool Chance(int inEvery) => random.Next(inEvery) == 0;

        private Guid[] People()
        {
            var count = Chance(10) ? random.Next(1, Splitter.MaxPeople + 1) : random.Next(1, 9);
            // Os ids também saem da semente, para a mesma conta se repetir em toda execução
            return [.. Enumerable.Range(0, count).Select(_ =>
            {
                var bytes = new byte[16];
                random.NextBytes(bytes);
                return new Guid(bytes);
            })];
        }

        private long Subtotal() => Chance(2) ? Between(1, 50_000) : Between(1, Splitter.MaxSubtotal);

        private int Fee() => random.Next(3) switch
        {
            0 => 0,
            1 => 1000,
            _ => random.Next(Splitter.MaxServiceFeeBasisPoints + 1),
        };

        private Guid[] SomeOf(Guid[] people)
        {
            var some = people.Where(_ => Chance(2)).ToArray();
            return some.Length > 0 ? some : [people[random.Next(people.Length)]];
        }

        /// <summary>Corta um valor em partes, na ordem: positivas, ou com zeros quando <paramref name="allowZero"/>.</summary>
        private long[] Cut(long amount, int parts, bool allowZero)
        {
            var cuts = new SortedSet<long> { 0, amount };
            var wanted = allowZero ? parts - 1 : (int)Math.Min(parts - 1, amount - 1);
            var points = new List<long>();
            while (points.Count < wanted)
            {
                var point = Between(allowZero ? 0 : 1, allowZero ? amount : amount - 1);
                if (allowZero || cuts.Add(point))
                {
                    points.Add(point);
                }
            }
            var edges = points.Append(0).Append(amount).Order().ToArray();
            return [.. edges.Zip(edges.Skip(1), (a, b) => b - a)];
        }

        private Expense Make(Guid[] people, long subtotal, Split split)
        {
            Payment payment = random.Next(3) switch
            {
                0 => new SinglePayer(people[random.Next(people.Length)]),
                1 => new EachPaidOwnShare(),
                _ => new SeveralPayers(new Dictionary<Guid, long>()),
            };
            var expense = new Expense(subtotal, Fee(), people, split, payment);
            if (payment is SeveralPayers)
            {
                // Quem pagou e quanto só dá para sortear sabendo o total, com a taxa
                var total = subtotal + Splitter.Calculate(expense with { Payment = new EachPaidOwnShare() }).Result!.Fee;
                var payers = SomeOf(people);
                var amounts = Cut(total, payers.Length, allowZero: true);
                expense = expense with { Payment = new SeveralPayers(payers.Zip(amounts).ToDictionary(p => p.First, p => p.Second)) };
            }
            return expense;
        }

        public Expense Equal()
        {
            var people = People();
            return Make(people, Subtotal(), new EqualSplit(SomeOf(people)));
        }

        public Expense Shares()
        {
            var people = People();
            var parts = SomeOf(people).ToDictionary(p => p, _ => random.Next(Splitter.MaxParts + 1));
            if (parts.Values.All(v => v == 0))
            {
                parts[parts.Keys.First()] = random.Next(1, Splitter.MaxParts + 1);
            }
            return Make(people, Subtotal(), new SharesSplit(parts));
        }

        public Expense Percentages()
        {
            var people = People();
            var some = SomeOf(people);
            var basisPoints = Cut(Splitter.WholeInBasisPoints, some.Length, allowZero: true);
            return Make(people, Subtotal(), new PercentagesSplit(some.Zip(basisPoints).ToDictionary(p => p.First, p => (int)p.Second)));
        }

        public Expense Amounts()
        {
            var people = People();
            var subtotal = Subtotal();
            var cents = Cut(subtotal, people.Length, allowZero: true);
            return Make(people, subtotal, new AmountsSplit(people.Zip(cents).ToDictionary(p => p.First, p => p.Second)));
        }

        private bool largestItemsDrawn;

        /// <summary>
        /// A maior conta por itens que o motor aceita: itens divididos por 1, 2, 3... até o limite
        /// de pessoas, com quase todo o valor numa só. É onde os números do cálculo ficam maiores.
        /// </summary>
        private static Expense LargestItems()
        {
            Guid[] people = [.. Enumerable.Range(1, Splitter.MaxPeople).Select(i => Guid.Parse($"00000000-0000-0000-0002-{i:000000000000}"))];
            var items = people.Select((_, k) => new Item($"Item {k + 1}", k == 0 ? Splitter.MaxSubtotal - people.Length + 1 : 1, people[..(k + 1)])).ToArray();
            return new Expense(Splitter.MaxSubtotal, Splitter.MaxServiceFeeBasisPoints, people, new ItemsSplit(items), new EachPaidOwnShare());
        }

        public Expense Items()
        {
            if (!largestItemsDrawn)
            {
                largestItemsDrawn = true;
                return LargestItems();
            }
            var people = People();
            var subtotal = Subtotal();
            var count = Chance(10) ? random.Next(1, Splitter.MaxItems + 1) : random.Next(1, 12);
            var values = Cut(subtotal, count, allowZero: false);
            var items = values.Select((cents, k) => new Item($"Item {k + 1}", cents, SomeOf(people))).ToArray();
            return Make(people, subtotal, new ItemsSplit(items));
        }

        public Expense Mixed()
        {
            var people = People();
            var subtotal = Subtotal();
            var own = people.Where(_ => Chance(3)).ToArray();
            // Se todo mundo pagar só o que consumiu, os itens precisam fechar a conta inteira
            var ownTotal = own.Length == people.Length ? subtotal : Between(0, subtotal);
            var perPerson = Cut(ownTotal, Math.Max(own.Length, 1), allowZero: true);
            var ownItems = new Dictionary<Guid, IReadOnlyList<long>>();
            for (var i = 0; i < own.Length; i++)
            {
                // Quem tem 0 de consumo próprio continua na divisão do resto
                if (perPerson[i] > 0)
                {
                    ownItems[own[i]] = Cut(perPerson[i], random.Next(1, 5), allowZero: false);
                }
            }
            // Quem não paga só o que consumiu entra na divisão do resto
            return Make(people, subtotal, new MixedSplit(ownItems, [.. people.Where(p => !ownItems.ContainsKey(p))]));
        }
    }
}
