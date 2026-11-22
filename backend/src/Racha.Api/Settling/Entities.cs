namespace Racha.Api.Settling;

/// <summary>
/// Um pagamento marcado: <see cref="FromMemberId"/> pagou <see cref="Amount"/> centavos para
/// <see cref="ToMemberId"/>, por fora do app (Pix, dinheiro, o que for). Só quem recebe marca,
/// ou um admin, se quem recebe não tem conta (rodada 2c, sem o "já paguei"). O pagamento não
/// muda depois de marcado: um engano se corrige apagando (decisão de 21/11/2026).
/// </summary>
public sealed class Payment
{
    /// <summary>Pagamentos por racha, contra abuso.</summary>
    public const int MaxPerGroup = 2000;

    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public Guid FromMemberId { get; set; }
    public Guid ToMemberId { get; set; }
    public long Amount { get; set; }

    /// <summary>Quem marcou. Fica vazio se o nome sair do racha.</summary>
    public Guid? RecordedByMemberId { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    /// <summary>Muda a cada mudança (apagar, desfazer): duas ao mesmo tempo, só a primeira passa.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Quando foi apagado. Fica guardado só enquanto dá para desfazer.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>A última mudança (marcar ou apagar), que quem fez pode desfazer até <see cref="UndoUntil"/>.</summary>
    public string? UndoKind { get; set; }

    public Guid? UndoMemberId { get; set; }
    public DateTimeOffset? UndoUntil { get; set; }
}
