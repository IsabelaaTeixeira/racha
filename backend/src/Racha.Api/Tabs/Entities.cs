namespace Racha.Api.Tabs;

// A comanda aberta do Racha rápido: os pedidos anotados durante a noite, antes de a conta do bar
// chegar. Fechar a conta transforma os pedidos numa conta do racha, dividida por itens.

/// <summary>
/// Um pedido anotado na comanda: o que chegou, quanto custou e quem pediu. Tem o mesmo formato
/// de um item da divisão por itens, porque é isso que ele vira ao fechar a conta.
/// </summary>
public sealed class TabOrder
{
    public const int DescriptionMaxLength = 60;

    /// <summary>Pedidos na comanda, o mesmo limite de itens de uma conta (cada pedido vira um item).</summary>
    public const int MaxPerTab = 200;

    public Guid Id { get; set; }
    public Guid GroupId { get; set; }

    /// <summary>"O que chegou?" (opcional: sem nome, o site mostra "Pedido 3").</summary>
    public string? Description { get; set; }

    /// <summary>Quanto custou, em centavos.</summary>
    public long Amount { get; set; }

    /// <summary>Quem anotou. Fica vazio se o nome sair do racha.</summary>
    public Guid? CreatedByMemberId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Muda a cada mudança. Quem edita manda a versão que viu: duas pessoas mudando o mesmo
    /// pedido, a segunda é avisada (como na edição de contas).
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>Quando foi tirado da comanda. Fica guardado só enquanto dá para desfazer.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// A conta em que o pedido virou item, quando fecharam a comanda. Fica guardado enquanto dá para
    /// desfazer o lançamento da conta: desfazer devolve os pedidos para a comanda.
    /// </summary>
    public Guid? ClosedExpenseId { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>A última mudança (anotar, mudar ou tirar), que quem fez pode desfazer até <see cref="UndoUntil"/>.</summary>
    public string? UndoKind { get; set; }

    public Guid? UndoMemberId { get; set; }
    public DateTimeOffset? UndoUntil { get; set; }

    /// <summary>Como o pedido estava antes da última mudança (JSON), para desfazer a mudança.</summary>
    public string? UndoSnapshot { get; set; }

    /// <summary>Quem pediu, na ordem em que a pessoa marcou.</summary>
    public List<TabOrderConsumer> Consumers { get; } = [];

    /// <summary>Se o pedido está na comanda (não foi tirado nem virou conta).</summary>
    public bool IsOpen => DeletedAt is null && ClosedExpenseId is null;
}

/// <summary>Uma pessoa que pediu. Um nome que está num pedido não sai do racha.</summary>
public sealed class TabOrderConsumer
{
    public Guid OrderId { get; set; }
    public Guid MemberId { get; set; }
    public int Position { get; set; }
}
