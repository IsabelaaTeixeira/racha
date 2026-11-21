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
/// Quantos centavos a mais ela recebeu dos que sobraram nas divisões (para mostrar na tela:
/// "você paga 1 centavo a mais").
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

        var extra = new int[people.Count];
        var consumption = expense.Split switch
        {
            EqualSplit equal => SplitEqually(subtotal, equal, index, extra),
            SharesSplit byParts => SplitByShares(subtotal, byParts, index, extra),
            PercentagesSplit percentages => SplitByPercentages(subtotal, percentages, index, extra),
            AmountsSplit amounts => SplitByAmounts(subtotal, amounts, index),
            ItemsSplit items => SplitByItems(subtotal, items, index, extra),
            MixedSplit mixed => SplitMixed(subtotal, mixed, index, extra),
            _ => throw new ArgumentException("Forma de dividir desconhecida.", nameof(expense)),
        };
        if (consumption.Error is not null)
        {
            return new SplitOutcome(null, consumption.Error);
        }

        // A taxa: arredondada ao centavo mais próximo (meio centavo para cima) e dividida na
        // proporção do que cada pessoa consumiu
        var fee = (long)((((Int128)subtotal * expense.ServiceFeeBasisPoints) + (WholeInBasisPoints / 2)) / WholeInBasisPoints);
        var fees = Distribute(fee, consumption.Cents!, extra);
        var totals = new long[people.Count];
        for (var i = 0; i < totals.Length; i++)
        {
            totals[i] = consumption.Cents![i] + fees[i];
        }
        var total = subtotal + fee;

        var paid = Pay(expense.Payment, total, totals, index, out var paymentError);
        if (paymentError is not null)
        {
            return new SplitOutcome(null, paymentError);
        }

        var shares = new Share[people.Count];
        for (var i = 0; i < shares.Length; i++)
        {
            shares[i] = new Share(people[i], consumption.Cents![i], fees[i], totals[i], paid![i], extra[i]);
        }
        return new SplitOutcome(new SplitResult(subtotal, fee, total, shares), null);
    }

    /// <summary>
    /// Divide um valor em centavos conforme os pesos. Cada pessoa recebe a parte inteira do que
    /// lhe cabe; os centavos que sobram vão um a um, na ordem da lista (a ordem fixa), para quem
    /// ficou com fração de centavo. Quem tem a parte exata, sem fração, nunca recebe centavo a
    /// mais. A soma das partes é sempre igual ao valor, e cada parte fica a menos de 1 centavo
    /// do valor exato.
    /// </summary>
    internal static long[] Distribute(long amount, IReadOnlyList<long> weights, int[] extra)
    {
        var result = new long[weights.Count];
        Int128 sum = 0;
        foreach (var weight in weights)
        {
            sum += weight;
        }
        if (sum <= 0 || amount == 0)
        {
            return result;
        }
        var hasFraction = new bool[weights.Count];
        long given = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            var exact = amount * (Int128)weights[i];
            result[i] = (long)(exact / sum);
            hasFraction[i] = exact % sum != 0;
            given += result[i];
        }
        // Sobram menos centavos do que pessoas com fração (a soma das frações é o que sobra, e
        // cada fração é menor que 1), então uma passada pela lista basta
        var left = amount - given;
        for (var i = 0; i < weights.Count && left > 0; i++)
        {
            if (hasFraction[i])
            {
                result[i]++;
                extra[i]++;
                left--;
            }
        }
        return result;
    }

    private sealed record Consumption(long[]? Cents, SplitError? Error)
    {
        public static Consumption Of(long[] cents) => new(cents, null);

        public static Consumption Fail(SplitErrorKind kind, string message, long cents = 0) => new(null, new SplitError(kind, message, cents));
    }

    private static Consumption SplitEqually(long subtotal, EqualSplit split, Dictionary<Guid, int> index, int[] extra)
    {
        var weights = new long[index.Count];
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
            return Consumption.Fail(SplitErrorKind.NoParticipants, "Escolha quem entra na divisão.");
        }
        return Consumption.Of(Distribute(subtotal, weights, extra));
    }

    private static Consumption SplitByShares(long subtotal, SharesSplit split, Dictionary<Guid, int> index, int[] extra)
    {
        var weights = new long[index.Count];
        foreach (var (person, parts) in split.Parts)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            if (parts is < 0 or > MaxParts)
            {
                return Consumption.Fail(SplitErrorKind.PartsOutOfRange, $"As partes vão de 0 a {MaxParts}.");
            }
            weights[i] = parts;
        }
        if (weights.All(w => w == 0))
        {
            return Consumption.Fail(SplitErrorKind.NoParts, "Coloque pelo menos uma parte.");
        }
        return Consumption.Of(Distribute(subtotal, weights, extra));
    }

    private static Consumption SplitByPercentages(long subtotal, PercentagesSplit split, Dictionary<Guid, int> index, int[] extra)
    {
        var weights = new long[index.Count];
        foreach (var (person, basisPoints) in split.BasisPoints)
        {
            if (!index.TryGetValue(person, out var i))
            {
                return Unknown();
            }
            if (basisPoints is < 0 or > WholeInBasisPoints)
            {
                return Consumption.Fail(SplitErrorKind.PercentageOutOfRange, "Cada porcentagem vai de 0% a 100%.");
            }
            weights[i] = basisPoints;
        }
        var sum = weights.Sum();
        if (sum != WholeInBasisPoints)
        {
            return Consumption.Fail(
                SplitErrorKind.PercentagesDoNotAddUp,
                $"As porcentagens somam {Money.FormatPercent((int)sum)}. Precisam somar 100%.",
                sum);
        }
        return Consumption.Of(Distribute(subtotal, weights, extra));
    }

    private static Consumption SplitByAmounts(long subtotal, AmountsSplit split, Dictionary<Guid, int> index)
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
                return Consumption.Fail(SplitErrorKind.AmountNegative, "Cada valor vai de R$ 0,00 até o valor da conta.");
            }
            cents[i] = amount;
        }
        var difference = subtotal - cents.Sum();
        if (difference > 0)
        {
            return Consumption.Fail(SplitErrorKind.AmountsShort, $"Faltam {Money.Format(difference)} pra fechar a conta.", difference);
        }
        if (difference < 0)
        {
            return Consumption.Fail(SplitErrorKind.AmountsOver, $"Passou {Money.Format(-difference)} do valor da conta.", -difference);
        }
        return Consumption.Of(cents);
    }

    private static Consumption SplitByItems(long subtotal, ItemsSplit split, Dictionary<Guid, int> index, int[] extra)
    {
        if (split.Items.Count > MaxItems)
        {
            return Consumption.Fail(SplitErrorKind.TooManyItems, $"A conta pode ter até {MaxItems} itens.");
        }
        var cents = new long[index.Count];
        long sum = 0;
        for (var k = 0; k < split.Items.Count; k++)
        {
            var item = split.Items[k];
            var name = string.IsNullOrWhiteSpace(item.Description) ? $"o item {k + 1}" : item.Description.Trim();
            if (item.Cents is <= 0 or > MaxSubtotal)
            {
                return Consumption.Fail(SplitErrorKind.ItemWithoutValue, $"Falta o valor de {name}.");
            }
            var weights = new long[index.Count];
            foreach (var person in item.Consumers)
            {
                if (!index.TryGetValue(person, out var i))
                {
                    return Unknown();
                }
                weights[i] = 1;
            }
            if (weights.All(w => w == 0))
            {
                return Consumption.Fail(SplitErrorKind.ItemWithoutConsumers, $"Falta marcar quem consumiu {name}.");
            }
            var parts = Distribute(item.Cents, weights, extra);
            for (var i = 0; i < cents.Length; i++)
            {
                cents[i] += parts[i];
            }
            sum += item.Cents;
        }
        var difference = subtotal - sum;
        if (difference > 0)
        {
            return Consumption.Fail(SplitErrorKind.ItemsShort, $"Falta anotar {Money.Format(difference)} pra fechar a conta.", difference);
        }
        if (difference < 0)
        {
            return Consumption.Fail(SplitErrorKind.ItemsOver, $"Os itens passam {Money.Format(-difference)} do valor da conta.", -difference);
        }
        return Consumption.Of(cents);
    }

    private static Consumption SplitMixed(long subtotal, MixedSplit split, Dictionary<Guid, int> index, int[] extra)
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
                return Consumption.Fail(SplitErrorKind.OwnAndDivision, "Cada pessoa paga o que consumiu ou entra na divisão, não as duas coisas.");
            }
            ownItems += items.Count;
            if (ownItems > MaxItems)
            {
                return Consumption.Fail(SplitErrorKind.TooManyItems, $"A conta pode ter até {MaxItems} itens.");
            }
            foreach (var item in items)
            {
                if (item is <= 0 or > MaxSubtotal)
                {
                    return Consumption.Fail(SplitErrorKind.ItemWithoutValue, "Falta o valor de um item.");
                }
                cents[i] += item;
                own += item;
            }
        }
        var rest = subtotal - own;
        if (rest < 0)
        {
            return Consumption.Fail(SplitErrorKind.OwnItemsOver, $"O que foi consumido passa {Money.Format(-rest)} do valor da conta.", -rest);
        }
        if (rest > 0 && inDivision.All(w => w == 0))
        {
            return Consumption.Fail(SplitErrorKind.NobodyInDivision, $"Sobram {Money.Format(rest)} sem ninguém na divisão.", rest);
        }
        var divided = Distribute(rest, inDivision, extra);
        for (var i = 0; i < cents.Length; i++)
        {
            cents[i] += divided[i];
        }
        return Consumption.Of(cents);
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

    private static Consumption Unknown() => Consumption.Fail(SplitErrorKind.UnknownPerson, "Essa pessoa não está na conta.");

    private static SplitOutcome Fail(SplitErrorKind kind, string message) => new(null, new SplitError(kind, message));
}
