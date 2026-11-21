using Racha.Api.Groups;
using Racha.Api.Splitting;

namespace Racha.Api.Expenses;

/// <summary>O que o site manda para lançar, editar ou prever uma conta.</summary>
/// <param name="Date">O dia da conta, no fuso de quem lança (a API só conhece o dia em UTC).</param>
/// <param name="ServiceFeeBasisPoints">A taxa de serviço em centésimos de ponto (1000 = 10%; 0 = sem taxa).</param>
/// <param name="Version">Ao editar, a versão da conta que a pessoa viu.</param>
public sealed record ExpenseRequest(
    string? Description,
    DateOnly? Date,
    long Subtotal,
    int ServiceFeeBasisPoints,
    SplitInput? Split,
    PaymentInput? Payment,
    int? Version = null);

/// <summary>Uma conta conferida e calculada, pronta para salvar.</summary>
/// <param name="People">As pessoas da conta, na ordem fixa dos centavos.</param>
public sealed record ExpenseDraft(
    string Description,
    DateOnly Date,
    long Subtotal,
    int ServiceFeeBasisPoints,
    SplitInput Split,
    PaymentInput Payment,
    IReadOnlyList<Guid> People,
    SplitResult Result);

/// <summary>
/// Confere o pedido de uma conta e calcula com o motor. Os erros voltam com a mensagem que o
/// app mostra. A forma de dividir e de pagar é guardada limpa (sem zeros, sem repetição e numa
/// ordem fixa), para duas contas iguais serem guardadas iguais.
/// </summary>
public static class ExpenseDrafts
{
    public const string DefaultDescription = "Conta";

    private const string InvalidDescription = "“O que foi?” pode ter até 60 caracteres.";
    private const string InvalidItemName = "O nome de cada item pode ter até 60 caracteres.";
    private const string NoDate = "Escolha o dia da conta.";
    private const string FutureDate = "A data da conta precisa ser até hoje.";
    private const string OldDate = "Confira a data da conta.";
    private const string QuickDate = "No racha rápido, a conta é sempre do dia em que foi lançada.";
    private const string ChooseSplit = "Escolha como dividir a conta.";
    private const string ChoosePayer = "Escolha quem pagou.";
    private const string EachOnlyQuick = "“Cada um pagou a sua parte” só existe no racha rápido.";
    private const string NotInGroup = "Essa pessoa não está no racha.";

    private static readonly DateOnly Earliest = new(2000, 1, 1);

    /// <param name="members">As pessoas do racha.</param>
    /// <param name="launcherId">Quem lançou (ou vai lançar): recebe os centavos que sobram primeiro.</param>
    /// <param name="today">O dia de hoje em UTC.</param>
    /// <param name="launchedOn">Ao editar, o dia da conta como está salvo.</param>
    public static (ExpenseDraft? Draft, string? Error) Build(
        ExpenseRequest request, GroupKind kind, IReadOnlyList<Member> members, Guid? launcherId, DateOnly today, DateOnly? launchedOn)
    {
        string description;
        if (string.IsNullOrWhiteSpace(request.Description))
        {
            description = DefaultDescription;
        }
        else if (MemberNames.Normalize(request.Description, Expense.DescriptionMaxLength) is { } clean)
        {
            description = clean;
        }
        else
        {
            return Fail(InvalidDescription);
        }

        if (DateError(request.Date, kind, today, launchedOn) is { } dateError)
        {
            return Fail(dateError);
        }

        var (split, splitError) = CleanSplit(request.Split);
        if (splitError is not null)
        {
            return Fail(splitError);
        }
        var (payment, paymentError) = CleanPayment(request.Payment, kind);
        if (paymentError is not null)
        {
            return Fail(paymentError);
        }

        // Quem aparece na conta precisa estar no racha
        var referenced = Referenced(split!, payment!);
        var inGroup = members.ToDictionary(m => m.Id);
        if (referenced.Any(id => !inGroup.ContainsKey(id)))
        {
            return Fail(NotInGroup);
        }

        // A ordem fixa dos centavos: quem lançou, depois a lista do racha (a ordem dos nomes)
        var people = referenced
            .OrderBy(id => id == launcherId ? 0 : 1)
            .ThenBy(id => inGroup[id].NameKey, StringComparer.Ordinal)
            .ThenBy(id => id)
            .ToList();

        var outcome = Splitter.Calculate(new Splitting.Expense(
            request.Subtotal, request.ServiceFeeBasisPoints, people, ToEngine(split!), ToEngine(payment!)));
        if (outcome.Error is { } error)
        {
            return Fail(error.Message);
        }
        return (new ExpenseDraft(description, request.Date!.Value, request.Subtotal, request.ServiceFeeBasisPoints, split!, payment!, people, outcome.Result!), null);
    }

    private static (ExpenseDraft?, string?) Fail(string message) => (null, message);

    private static string? DateError(DateOnly? date, GroupKind kind, DateOnly today, DateOnly? launchedOn)
    {
        if (date is not { } day)
        {
            return NoDate;
        }
        if (kind == GroupKind.Quick)
        {
            // O dia de quem lança pode ser ontem ou amanhã em UTC (o Brasil fica atrás do UTC; outros
            // fusos, à frente). Editar não muda o dia.
            var valid = launchedOn is { } launched ? day == launched : day >= today.AddDays(-1) && day <= today.AddDays(1);
            return valid ? null : QuickDate;
        }
        if (day > today.AddDays(1))
        {
            return FutureDate;
        }
        return day < Earliest ? OldDate : null;
    }

    private static (SplitInput?, string?) CleanSplit(SplitInput? split)
    {
        switch (split?.Method)
        {
            case SplitMethods.Equal:
                return (new SplitInput(SplitMethods.Equal, Participants: Distinct(split.Participants)), null);
            case SplitMethods.Shares:
                return (new SplitInput(SplitMethods.Shares, Parts: WithoutZeros(split.Parts)), null);
            case SplitMethods.Percentages:
                return (new SplitInput(SplitMethods.Percentages, Percentages: WithoutZeros(split.Percentages)), null);
            case SplitMethods.Amounts:
                return (new SplitInput(SplitMethods.Amounts, Amounts: WithoutZeros(split.Amounts)), null);
            case SplitMethods.Items:
                {
                    var items = new List<ItemInput>();
                    foreach (var item in split.Items ?? [])
                    {
                        if (ItemName(item.Description) is not { } name)
                        {
                            return (null, InvalidItemName);
                        }
                        items.Add(new ItemInput(name, item.Cents, Distinct(item.Consumers)));
                    }
                    return (new SplitInput(SplitMethods.Items, Items: items), null);
                }
            case SplitMethods.Mixed:
                {
                    var own = new Dictionary<Guid, IReadOnlyList<OwnItemInput>>();
                    foreach (var (person, list) in (split.OwnItems ?? new Dictionary<Guid, IReadOnlyList<OwnItemInput>>()).OrderBy(e => e.Key))
                    {
                        var items = new List<OwnItemInput>();
                        foreach (var item in list ?? [])
                        {
                            if (ItemName(item.Description) is not { } name)
                            {
                                return (null, InvalidItemName);
                            }
                            items.Add(new OwnItemInput(name, item.Cents));
                        }
                        // Quem marcou "pago o que consumi" sem nenhum item não tem consumo próprio
                        if (items.Count > 0)
                        {
                            own[person] = items;
                        }
                    }
                    return (new SplitInput(SplitMethods.Mixed, OwnItems: own, Division: Distinct(split.Division)), null);
                }
            default:
                return (null, ChooseSplit);
        }
    }

    private static (PaymentInput?, string?) CleanPayment(PaymentInput? payment, GroupKind kind) => payment?.Method switch
    {
        PaymentMethods.OnePayer when payment.Payer is { } payer => (new PaymentInput(PaymentMethods.OnePayer, Payer: payer), null),
        PaymentMethods.Several => (new PaymentInput(PaymentMethods.Several, Amounts: WithoutZeros(payment.Amounts)), null),
        PaymentMethods.Each when kind == GroupKind.Quick => (new PaymentInput(PaymentMethods.Each), null),
        PaymentMethods.Each => (null, EachOnlyQuick),
        _ => (null, ChoosePayer),
    };

    // O nome de um item: pode ficar vazio (a mensagem de erro usa "o item 1")
    private static string? ItemName(string? description) =>
        string.IsNullOrWhiteSpace(description) ? "" : MemberNames.Normalize(description, Expense.DescriptionMaxLength);

    private static List<Guid> Distinct(IReadOnlyList<Guid>? ids) => [.. (ids ?? []).Distinct().Order()];

    private static Dictionary<Guid, T> WithoutZeros<T>(IReadOnlyDictionary<Guid, T>? values)
        where T : struct, IEquatable<T> =>
        (values ?? new Dictionary<Guid, T>()).Where(e => !e.Value.Equals(default)).OrderBy(e => e.Key).ToDictionary(e => e.Key, e => e.Value);

    /// <summary>Todo mundo que aparece na conta: quem consumiu, quem foi marcado e quem pagou.</summary>
    public static HashSet<Guid> Referenced(SplitInput split, PaymentInput payment)
    {
        var people = new HashSet<Guid>();
        people.UnionWith(split.Participants ?? []);
        people.UnionWith(split.Parts?.Keys ?? []);
        people.UnionWith(split.Percentages?.Keys ?? []);
        people.UnionWith(split.Amounts?.Keys ?? []);
        foreach (var item in split.Items ?? [])
        {
            people.UnionWith(item.Consumers ?? []);
        }
        people.UnionWith(split.OwnItems?.Keys ?? []);
        people.UnionWith(split.Division ?? []);
        if (payment.Payer is { } payer)
        {
            people.Add(payer);
        }
        people.UnionWith(payment.Amounts?.Keys ?? []);
        return people;
    }

    private static Split ToEngine(SplitInput split) => split.Method switch
    {
        SplitMethods.Equal => new EqualSplit(split.Participants!),
        SplitMethods.Shares => new SharesSplit(split.Parts!),
        SplitMethods.Percentages => new PercentagesSplit(split.Percentages!),
        SplitMethods.Amounts => new AmountsSplit(split.Amounts!),
        SplitMethods.Items => new ItemsSplit([.. split.Items!.Select(i => new Item(i.Description ?? "", i.Cents, i.Consumers!))]),
        _ => new MixedSplit(split.OwnItems!.ToDictionary(e => e.Key, e => (IReadOnlyList<long>)[.. e.Value.Select(i => i.Cents)]), split.Division!),
    };

    private static Payment ToEngine(PaymentInput payment) => payment.Method switch
    {
        PaymentMethods.OnePayer => new SinglePayer(payment.Payer!.Value),
        PaymentMethods.Several => new SeveralPayers(payment.Amounts!),
        _ => new EachPaidOwnShare(),
    };
}
