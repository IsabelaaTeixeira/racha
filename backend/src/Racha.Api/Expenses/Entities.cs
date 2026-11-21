namespace Racha.Api.Expenses;

// As contas de um racha (no Racha fixo, a tela diz "despesa"; aqui é sempre Expense).

/// <summary>
/// Uma conta lançada. Guarda o que foi digitado (a forma de dividir e de pagar, para editar
/// abrir já preenchido) e o resultado: quanto cada pessoa consumiu, pagou e deve. O resultado só
/// muda quando alguém edita a conta: uma regra de cálculo nova não mexe em contas antigas
/// (decisão de 20/11/2026).
/// </summary>
public sealed class Expense
{
    public const int DescriptionMaxLength = 60;

    /// <summary>Contas por racha, contra abuso.</summary>
    public const int MaxPerGroup = 1000;

    public Guid Id { get; set; }
    public Guid GroupId { get; set; }

    /// <summary>"O que foi?" (Pizza, Pousada). Vazio vira "Conta", como no protótipo.</summary>
    public required string Description { get; set; }

    /// <summary>O dia da conta (no Racha rápido, sempre o dia em que foi lançada).</summary>
    public DateOnly Date { get; set; }

    /// <summary>O valor da conta, sem a taxa, em centavos.</summary>
    public long Subtotal { get; set; }

    /// <summary>A taxa de serviço em centésimos de ponto (1000 = 10%).</summary>
    public int ServiceFeeBasisPoints { get; set; }

    public long Fee { get; set; }
    public long Total { get; set; }

    /// <summary>A forma de dividir, como foi digitada (JSON de <see cref="SplitInput"/>).</summary>
    public required string Split { get; set; }

    /// <summary>Quem pagou, como foi digitado (JSON de <see cref="PaymentInput"/>).</summary>
    public required string Payment { get; set; }

    /// <summary>Quem lançou. Fica vazio se o nome sair do racha; aí só os admins editam.</summary>
    public Guid? CreatedByMemberId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Conta quantas vezes a conta mudou. Quem edita manda a versão que viu: se ela não é mais a
    /// atual, alguém mudou a conta no meio, e a edição é recusada (decisão de 20/11/2026).
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Quando foi apagada. A conta apagada fica guardada só enquanto dá para desfazer; depois a
    /// limpeza apaga de vez.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>A última mudança, que quem fez pode desfazer até <see cref="UndoUntil"/>.</summary>
    public string? UndoKind { get; set; }

    public Guid? UndoMemberId { get; set; }
    public DateTimeOffset? UndoUntil { get; set; }

    /// <summary>Como a conta estava antes da última edição (JSON), para desfazer a edição.</summary>
    public string? UndoSnapshot { get; set; }

    public List<ExpenseShare> Shares { get; } = [];
}

/// <summary>A parte de uma pessoa numa conta, como o motor calculou.</summary>
public sealed class ExpenseShare
{
    public Guid ExpenseId { get; set; }
    public Guid MemberId { get; set; }

    /// <summary>A posição na ordem fixa dos centavos (quem lançou primeiro, depois a lista do racha).</summary>
    public int Position { get; set; }

    public long Consumption { get; set; }
    public long Fee { get; set; }
    public long Total { get; set; }
    public long Paid { get; set; }
    public int ExtraCents { get; set; }
}

/// <summary>As mudanças que dá para desfazer.</summary>
public static class UndoKinds
{
    public const string Added = "added";
    public const string Changed = "changed";
    public const string Deleted = "deleted";
}

/// <summary>As formas de dividir, como a API recebe e devolve.</summary>
public static class SplitMethods
{
    public const string Equal = "equal";
    public const string Shares = "shares";
    public const string Percentages = "percentages";
    public const string Amounts = "amounts";
    public const string Items = "items";
    public const string Mixed = "mixed";
}

/// <summary>As formas de pagar.</summary>
public static class PaymentMethods
{
    /// <summary>Uma pessoa pagou tudo.</summary>
    public const string OnePayer = "single";

    /// <summary>Várias pessoas pagaram, cada uma um valor.</summary>
    public const string Several = "several";

    /// <summary>"Cada um pagou a sua parte", direto no caixa (só no Racha rápido).</summary>
    public const string Each = "each";
}

/// <summary>
/// A forma de dividir. Só os campos do <see cref="Method"/> escolhido valem: por igual,
/// <see cref="Participants"/>; por partes, <see cref="Parts"/>; por porcentagem,
/// <see cref="Percentages"/> (em centésimos de ponto: 3333 = 33,33%); por valores,
/// <see cref="Amounts"/> (centavos); por itens, <see cref="Items"/>; misto,
/// <see cref="OwnItems"/> (quem paga o que consumiu) e <see cref="Division"/> (quem divide o resto).
/// </summary>
public sealed record SplitInput(
    string? Method,
    IReadOnlyList<Guid>? Participants = null,
    IReadOnlyDictionary<Guid, int>? Parts = null,
    IReadOnlyDictionary<Guid, int>? Percentages = null,
    IReadOnlyDictionary<Guid, long>? Amounts = null,
    IReadOnlyList<ItemInput>? Items = null,
    IReadOnlyDictionary<Guid, IReadOnlyList<OwnItemInput>>? OwnItems = null,
    IReadOnlyList<Guid>? Division = null);

/// <summary>Um item da conta e quem consumiu (um item de várias pessoas é dividido por igual).</summary>
public sealed record ItemInput(string? Description, long Cents, IReadOnlyList<Guid>? Consumers);

/// <summary>Um item de quem, no misto, paga só o que consumiu.</summary>
public sealed record OwnItemInput(string? Description, long Cents);

/// <summary>Quem pagou: <see cref="Payer"/> (uma pessoa) ou <see cref="Amounts"/> (várias, em centavos).</summary>
public sealed record PaymentInput(string? Method, Guid? Payer = null, IReadOnlyDictionary<Guid, long>? Amounts = null);
