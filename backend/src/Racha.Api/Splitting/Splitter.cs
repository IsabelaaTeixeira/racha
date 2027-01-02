namespace Racha.Api.Splitting;

// O motor de cálculo das contas (M3). Não sabe nada de banco nem de telas: recebe uma conta e
// devolve quanto cada pessoa consumiu, a parte de cada uma na taxa e quanto cada uma pagou, ou o
// motivo de a conta ainda não fechar. As regras vêm de docs/visao.md e do protótipo aprovado.

/// <summary>Uma conta para dividir.</summary>
/// <param name="Subtotal">O valor da conta, sem a taxa de serviço, em centavos.</param>
/// <param name="ServiceFeeBasisPoints">
/// A taxa de serviço em centésimos de ponto percentual (1000 = 10%; 0 = sem taxa). Ela é somada
/// ao valor da conta e dividida na proporção do que cada pessoa consumiu.
/// </param>
/// <param name="People">
/// Quem pode aparecer na conta, na ordem em que recebem os centavos que sobram (a ordem fixa
/// decidida: quem lança a conta primeiro, depois a lista do racha).
/// </param>
public sealed record Expense(long Subtotal, int ServiceFeeBasisPoints, IReadOnlyList<Guid> People, Split Split, Payment Payment);

/// <summary>Como dividir o valor da conta (as seis formas da visão).</summary>
public abstract record Split;

/// <summary>Por igual, entre todos ou só entre algumas pessoas.</summary>
public sealed record EqualSplit(IReadOnlyCollection<Guid> Participants) : Split;

/// <summary>Por partes (um casal conta como 2). Quem não aparece, ou tem 0, fica de fora.</summary>
public sealed record SharesSplit(IReadOnlyDictionary<Guid, int> Parts) : Split;

/// <summary>Por porcentagem, em centésimos de ponto (3333 = 33,33%). Precisam somar 100%.</summary>
public sealed record PercentagesSplit(IReadOnlyDictionary<Guid, int> BasisPoints) : Split;

/// <summary>Por valores exatos do consumo de cada pessoa. Precisam somar o valor da conta.</summary>
public sealed record AmountsSplit(IReadOnlyDictionary<Guid, long> Cents) : Split;

/// <summary>
/// Por itens: a conta inteira anotada item por item. Um item de várias pessoas é dividido por
/// igual entre elas. Os itens precisam somar o valor da conta.
/// </summary>
public sealed record ItemsSplit(IReadOnlyList<Item> Items) : Split;

/// <summary>
/// Misto: quem está em <see cref="OwnItems"/> paga o que consumiu (os valores dos itens dela); o
/// resto da conta é dividido por igual entre quem está em <see cref="Division"/>. Cada pessoa
/// fica num dos dois lados, e quem não está em nenhum (como alguém que só pagou) não consome
/// nada. Sem ninguém marcado, o app põe todo mundo na divisão.
/// </summary>
public sealed record MixedSplit(IReadOnlyDictionary<Guid, IReadOnlyList<long>> OwnItems, IReadOnlyCollection<Guid> Division) : Split;

public sealed record Item(string Description, long Cents, IReadOnlyCollection<Guid> Consumers);

/// <summary>Quem pagou a conta.</summary>
public abstract record Payment;

/// <summary>Uma pessoa pagou tudo.</summary>
public sealed record SinglePayer(Guid Person) : Payment;

/// <summary>Várias pessoas pagaram, cada uma um valor. Precisam somar o total.</summary>
public sealed record SeveralPayers(IReadOnlyDictionary<Guid, long> Cents) : Payment;

/// <summary>"Cada um pagou a sua parte", direto no caixa.</summary>
public sealed record EachPaidOwnShare : Payment;

/// <summary>A parte de uma pessoa na conta.</summary>
/// <param name="Consumption">O que consumiu (a parte no valor da conta).</param>
/// <param name="Fee">A parte na taxa de serviço.</param>
/// <param name="Total">Quanto é a parte dela: consumo mais taxa.</param>
/// <param name="Paid">Quanto ela pagou da conta.</param>
/// <param name="ExtraCents">
/// 1 quando ela ficou com um dos centavos que sobraram no total da conta, já com a taxa (para
/// mostrar na tela: "você paga 1 centavo a mais"); senão, 0.
/// </param>
public sealed record Share(Guid Person, long Consumption, long Fee, long Total, long Paid, int ExtraCents);

public sealed record SplitResult(long Subtotal, long Fee, long Total, IReadOnlyList<Share> Shares);

public enum SplitErrorKind
{
    SubtotalMissing,
    SubtotalTooLarge,
    FeeOutOfRange,
    NoPeople,
    TooManyPeople,
    UnknownPerson,
    NoParticipants,
    PartsOutOfRange,
    NoParts,
    PercentageOutOfRange,
    PercentagesDoNotAddUp,
    AmountNegative,
    AmountsShort,
    AmountsOver,
    TooManyItems,
    ItemWithoutValue,
    ItemWithoutConsumers,
    ItemsShort,
    ItemsOver,
    OwnItemsOver,
    OwnAndDivision,
    NobodyInDivision,
    PaymentNegative,
    PaymentsShort,
    PaymentsOver,
}

/// <summary>Por que a conta ainda não fecha, com a mensagem que o app mostra no passo em que o erro nasce.</summary>
public sealed record SplitError(SplitErrorKind Kind, string Message, long Cents = 0);

/// <summary>Ou a conta dividida, ou o motivo de ela não fechar.</summary>
public sealed record SplitOutcome(SplitResult? Result, SplitError? Error)
{
    public bool Succeeded => Result is not null;
}

public static class Splitter
{
    /// <summary>R$ 1.000.000,00 por conta, contra abuso.</summary>
    public const long MaxSubtotal = 100_000_000;

    public const int MaxItems = 200;
    public const int MaxPeople = 50;

    /// <summary>A taxa de serviço vai de 0% a 30%.</summary>
    public const int MaxServiceFeeBasisPoints = 3000;

    public const int MaxParts = 99;
    public const int WholeInBasisPoints = 10_000;

    public static SplitOutcome Calculate(Expense expense)
    {
        ArgumentNullException.ThrowIfNull(expense);
        var subtotal = expense.Subtotal;
        if (subtotal <= 0)
        {
            return Fail(SplitErrorKind.SubtotalMissing, "Digite quanto deu a conta.");
        }
        if (subtotal > MaxSubtotal)
        {
            return Fail(SplitErrorKind.SubtotalTooLarge, $"A conta pode ter até {Money.Format(MaxSubtotal)}.");
        }
        if (expense.ServiceFeeBasisPoints is < 0 or > MaxServiceFeeBasisPoints)
        {
            return Fail(SplitErrorKind.FeeOutOfRange, "A taxa de serviço vai de 0% a 30%.");
        }

        var people = expense.People;
        if (people.Count == 0)
        {
            return Fail(SplitErrorKind.NoPeople, "A conta precisa de pelo menos uma pessoa.");
        }
        if (people.Count > MaxPeople)
        {
            return Fail(SplitErrorKind.TooManyPeople, $"A conta pode ter até {MaxPeople} pessoas.");
        }
        var index = new Dictionary<Guid, int>(people.Count);
        foreach (var person in people)
        {
            if (!index.TryAdd(person, index.Count))
            {
                return Fail(SplitErrorKind.UnknownPerson, "A mesma pessoa aparece duas vezes na conta.");
            }
        }

        var weighing = expense.Split switch
        {
            EqualSplit equal => WeighEqually(equal, index),
            SharesSplit byParts => WeighByShares(byParts, index),
            PercentagesSplit percentages => WeighByPercentages(percentages, index),
            AmountsSplit amounts => WeighByAmounts(subtotal, amounts, index),
            ItemsSplit items => WeighByItems(subtotal, items, index),
            MixedSplit mixed => WeighMixed(subtotal, mixed, index),
            _ => throw new ArgumentException("Forma de dividir desconhecida.", nameof(expense)),
        };
        if (weighing.Error is not null)
        {
            return new SplitOutcome(null, weighing.Error);
        }
        var weights = weighing.Weights!;

        // A taxa: arredondada ao centavo mais próximo (meio centavo para cima)
        var fee = (long)((((Int128)subtotal * expense.ServiceFeeBasisPoints) + (WholeInBasisPoints / 2)) / WholeInBasisPoints);
        var total = subtotal + fee;

        // O valor da conta e o total são divididos com os mesmos pesos, e a taxa de cada pessoa é
        // a diferença. Dividir a taxa à parte somaria dois arredondamentos: as primeiras pessoas
        // da ordem ficariam com um centavo que sobrou do consumo e outro da taxa. Os centavos do
        // consumo vão antes para quem tem taxa que os cubra; os do total, antes para quem já
        // ficou com um no consumo sem ter essa taxa. Assim nenhuma taxa fica negativa
        var weightOfAll = Sum(weights);
        long WholePart(long amount, int i) => (long)(amount * weights[i] / weightOfAll);
        var consumption = Distribute(subtotal, weights, new int[people.Count], i => WholePart(total, i) > WholePart(subtotal, i));
        var extra = new int[people.Count];
        var totals = Distribute(total, weights, extra, i => consumption[i] > WholePart(total, i));

        var paid = Pay(expense.Payment, total, totals, index, out var paymentError);
        if (paymentError is not null)
        {
            return new SplitOutcome(null, paymentError);
        }

        var shares = new Share[people.Count];
        for (var i = 0; i < shares.Length; i++)
        {
            shares[i] = new Share(people[i], consumption[i], totals[i] - consumption[i], totals[i], paid![i], extra[i]);
        }
        return new SplitOutcome(new SplitResult(subtotal, fee, total, shares), null);
    }

    /// <summary>
    /// Divide um valor em centavos conforme os pesos. Cada pessoa recebe a parte inteira do que
    /// lhe cabe; os centavos que sobram vão um a um, na ordem da lista (a ordem fixa), para quem
    /// ficou com fração de centavo. Quem tem a parte exata, sem fração, nunca recebe centavo a
    /// mais. A soma das partes é sempre igual ao valor, e cada parte fica a menos de 1 centavo
    /// do valor exato. Com <paramref name="first"/>, quem ele aponta recebe antes dos outros, e a
    /// ordem da lista vale dentro de cada grupo.
    /// </summary>
    internal static long[] Distribute(long amount, IReadOnlyList<Int128> weights, int[] extra, Func<int, bool>? first = null)
    {
        var result = new long[weights.Count];
        var sum = Sum(weights);
        if (sum <= 0 || amount == 0)
        {
            return result;
        }
        var hasFraction = new bool[weights.Count];
        long given = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            var exact = amount * weights[i];
            result[i] = (long)(exact / sum);
            hasFraction[i] = exact % sum != 0;
            given += result[i];
        }
        // Sobram menos centavos do que pessoas com fração (a soma das frações é o que sobra, e
        // cada fração é menor que 1), então cada pessoa recebe no máximo um
        var left = amount - given;
        var order = Enumerable.Range(0, weights.Count).Where(i => hasFraction[i]);
        foreach (var i in first is null ? order : order.OrderByDescending(first))
        {
            if (left == 0)
            {
                break;
            }
            result[i]++;
            extra[i]++;
            left--;
        }
        return result;
    }

    private static Int128 Sum(IReadOnlyList<Int128> weights)
    {
        Int128 sum = 0;
        foreach (var weight in weights)
        {
            sum += weight;
        }
        return sum;
    }

    /// <summary>
    /// Quanto da conta cabe a cada pessoa, em proporção e sem arredondar, ou o motivo de a forma
    /// de dividir não fechar.
    /// </summary>
    private sealed record Weighing(Int128[]? Weights, SplitError? Error)
    {
        public static Weighing Of(Int128[] weights) => new(weights, null);

        public static Weighing Fail(SplitErrorKind kind, string message, long cents = 0) => new(null, new SplitError(kind, message, cents));
    }

    private static Weighing WeighEqually(EqualSplit split, Dictionary<Guid, int> index)
    {
        var weights = new Int128[index.Count];
        foreach (var person in split.Participants)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            weights[i] = 1;
        }
        if (weights.All(w => w == 0))
        {
            return Weighing.Fail(SplitErrorKind.NoParticipants, "Escolha quem entra na divisão.");
        }
        return Weighing.Of(weights);
    }

    private static Weighing WeighByShares(SharesSplit split, Dictionary<Guid, int> index)
    {
        var weights = new Int128[index.Count];
        foreach (var (person, parts) in split.Parts)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            if (parts is < 0 or > MaxParts)
            {
                return Weighing.Fail(SplitErrorKind.PartsOutOfRange, $"As partes vão de 0 a {MaxParts}.");
            }
            weights[i] = parts;
        }
        if (weights.All(w => w == 0))
        {
            return Weighing.Fail(SplitErrorKind.NoParts, "Coloque pelo menos uma parte.");
        }
        return Weighing.Of(weights);
    }

    private static Weighing WeighByPercentages(PercentagesSplit split, Dictionary<Guid, int> index)
    {
        var weights = new Int128[index.Count];
        foreach (var (person, basisPoints) in split.BasisPoints)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            if (basisPoints is < 0 or > WholeInBasisPoints)
            {
                return Weighing.Fail(SplitErrorKind.PercentageOutOfRange, "Cada porcentagem vai de 0% a 100%.");
            }
            weights[i] = basisPoints;
        }
        var sum = (int)Sum(weights);
        if (sum != WholeInBasisPoints)
        {
            return Weighing.Fail(
                SplitErrorKind.PercentagesDoNotAddUp,
                $"As porcentagens somam {Money.FormatPercent(sum)}. Precisam somar 100%.",
                sum);
        }
        return Weighing.Of(weights);
    }

    private static Weighing WeighByAmounts(long subtotal, AmountsSplit split, Dictionary<Guid, int> index)
    {
        var cents = new long[index.Count];
        foreach (var (person, amount) in split.Cents)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            if (amount is < 0 or > MaxSubtotal)
            {
                return Weighing.Fail(SplitErrorKind.AmountNegative, "Cada valor vai de R$ 0,00 até o valor da conta.");
            }
            cents[i] = amount;
        }
        var difference = subtotal - cents.Sum();
        if (difference > 0)
        {
            return Weighing.Fail(SplitErrorKind.AmountsShort, $"Faltam {Money.Format(difference)} pra fechar a conta.", difference);
        }
        if (difference < 0)
        {
            return Weighing.Fail(SplitErrorKind.AmountsOver, $"Passou {Money.Format(-difference)} do valor da conta.", -difference);
        }
        return Weighing.Of([.. cents.Select(c => (Int128)c)]);
    }

    private static Weighing WeighByItems(long subtotal, ItemsSplit split, Dictionary<Guid, int> index)
    {
        if (split.Items.Count > MaxItems)
        {
            return Weighing.Fail(SplitErrorKind.TooManyItems, $"A conta pode ter até {MaxItems} itens.");
        }
        var consumers = new List<HashSet<int>>(split.Items.Count);
        long sum = 0;
        for (var k = 0; k < split.Items.Count; k++)
        {
            var item = split.Items[k];
            var name = string.IsNullOrWhiteSpace(item.Description) ? $"o item {k + 1}" : item.Description.Trim();
            if (item.Cents is <= 0 or > MaxSubtotal)
            {
                return Weighing.Fail(SplitErrorKind.ItemWithoutValue, $"Falta o valor de {name}.");
            }
            var who = new HashSet<int>();
            foreach (var person in item.Consumers)
            {
                if (!index.TryGetValue(person, out var i))
                {
                    return Unknown();
                }
                who.Add(i);
            }
            if (who.Count == 0)
            {
                return Weighing.Fail(SplitErrorKind.ItemWithoutConsumers, $"Falta marcar quem consumiu {name}.");
            }
            consumers.Add(who);
            sum += item.Cents;
        }
        var difference = subtotal - sum;
        if (difference > 0)
        {
            return Weighing.Fail(SplitErrorKind.ItemsShort, $"Falta anotar {Money.Format(difference)} pra fechar a conta.", difference);
        }
        if (difference < 0)
        {
            return Weighing.Fail(SplitErrorKind.ItemsOver, $"Os itens passam {Money.Format(-difference)} do valor da conta.", -difference);
        }
        // A parte de cada um num item é uma fração (valor ÷ quantos consumiram). Multiplicar todas
        // pelo mínimo múltiplo comum deixa só inteiros, sem arredondar item por item. No pior caso
        // (itens de 1 a 50 pessoas e a conta no limite), os números chegam a um quarto do que cabe
        // no Int128. Aumentar MaxPeople exige rever isto, e o teste por itens cobre esse caso
        var common = consumers.Aggregate(Int128.One, (all, who) => LeastCommonMultiple(all, who.Count));
        var weights = new Int128[index.Count];
        for (var k = 0; k < consumers.Count; k++)
        {
            foreach (var i in consumers[k])
            {
                weights[i] += split.Items[k].Cents * (common / consumers[k].Count);
            }
        }
        return Weighing.Of(weights);
    }

    private static Int128 LeastCommonMultiple(Int128 a, Int128 b)
    {
        var (divisor, rest) = (a, b);
        while (rest != 0)
        {
            (divisor, rest) = (rest, divisor % rest);
        }
        return a / divisor * b;
    }

    private static Weighing WeighMixed(long subtotal, MixedSplit split, Dictionary<Guid, int> index)
    {
        var cents = new long[index.Count];
        var inDivision = new long[index.Count];
        foreach (var person in split.Division)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            inDivision[i] = 1;
        }
        var ownItems = 0;
        long own = 0;
        foreach (var (person, items) in split.OwnItems)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            if (inDivision[i] == 1)
            {
                return Weighing.Fail(SplitErrorKind.OwnAndDivision, "Cada pessoa paga o que consumiu ou entra na divisão, não as duas coisas.");
            }
            ownItems += items.Count;
            if (ownItems > MaxItems)
            {
                return Weighing.Fail(SplitErrorKind.TooManyItems, $"A conta pode ter até {MaxItems} itens.");
            }
            foreach (var item in items)
            {
                if (item is <= 0 or > MaxSubtotal)
                {
                    return Weighing.Fail(SplitErrorKind.ItemWithoutValue, "Falta o valor de um item.");
                }
                cents[i] += item;
                own += item;
            }
        }
        var rest = subtotal - own;
        if (rest < 0)
        {
            return Weighing.Fail(SplitErrorKind.OwnItemsOver, $"O que foi consumido passa {Money.Format(-rest)} do valor da conta.", -rest);
        }
        if (rest > 0 && inDivision.All(w => w == 0))
        {
            return Weighing.Fail(SplitErrorKind.NobodyInDivision, $"Sobram {Money.Format(rest)} sem ninguém na divisão.", rest);
        }
        // Quem divide o resto fica com resto ÷ pessoas na divisão. Multiplicar tudo por essa
        // quantidade deixa só inteiros, e quem paga o que consumiu continua com a parte exata
        var dividing = Math.Max(inDivision.Sum(), 1);
        return Weighing.Of([.. cents.Select((c, i) => ((Int128)c * dividing) + (rest * inDivision[i]))]);
    }

    private static long[]? Pay(Payment payment, long total, long[] totals, Dictionary<Guid, int> index, out SplitError? error)
    {
        error = null;
        var paid = new long[totals.Length];
        switch (payment)
        {
            case SinglePayer single:
                if (!index.TryGetValue(single.Person, out var payer))
                {
                    error = Unknown().Error;
                    return null;
                }
                paid[payer] = total;
                return paid;
            case EachPaidOwnShare:
                return [.. totals];
            case SeveralPayers several:
                foreach (var (person, amount) in several.Cents)
                {
                    if (!index.TryGetValue(person, out var i))
                    {
                        error = Unknown().Error;
                        return null;
                    }
                    if (amount is < 0 or > MaxSubtotal * 2)
                    {
                        error = new SplitError(SplitErrorKind.PaymentNegative, "Cada valor pago vai de R$ 0,00 até o total da conta.");
                        return null;
                    }
                    paid[i] = amount;
                }
                var difference = total - paid.Sum();
                if (difference > 0)
                {
                    error = new SplitError(
                        SplitErrorKind.PaymentsShort,
                        $"Faltam {Money.Format(difference)} no que foi pago pra bater com o total de {Money.Format(total)}.",
                        difference);
                    return null;
                }
                if (difference < 0)
                {
                    error = new SplitError(
                        SplitErrorKind.PaymentsOver,
                        $"O que foi pago passa {Money.Format(-difference)} do total de {Money.Format(total)}.",
                        -difference);
                    return null;
                }
                return paid;
            default:
                throw new ArgumentException("Forma de pagamento desconhecida.", nameof(payment));
        }
    }

    private static Weighing Unknown() => Weighing.Fail(SplitErrorKind.UnknownPerson, "Essa pessoa não está na conta.");

    private static SplitOutcome Fail(SplitErrorKind kind, string message) => new(null, new SplitError(kind, message));
}
