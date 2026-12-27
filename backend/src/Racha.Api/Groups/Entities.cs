using System.Text.Json;
using Racha.Api.Accounts;

namespace Racha.Api.Groups;

/// <summary>Os dois jeitos de usar o Racha (docs/visao.md).</summary>
public enum GroupKind
{
    /// <summary>Racha rápido: a conta na hora (bar, passeio).</summary>
    Quick,

    /// <summary>Racha fixo: o grupo ao longo do tempo (viagem, república, família).</summary>
    Ongoing,
}

/// <summary>Um racha. Na interface é sempre "racha"; no código, um grupo de pessoas.</summary>
public sealed class Group
{
    public const int NameMaxLength = 60;

    /// <summary>Pessoas por racha, contra abuso (decisão de 20/11/2026).</summary>
    public const int MaxMembers = 50;

    public Guid Id { get; set; }
    public required string Name { get; set; }
    public GroupKind Kind { get; set; }

    /// <summary>Só real por enquanto, mas guardada desde já para outras moedas entrarem depois.</summary>
    public string Currency { get; set; } = "BRL";

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>A versão do link de convite: gerar um link novo soma um, e o antigo para de valer.</summary>
    public int InviteVersion { get; set; } = 1;

    /// <summary>O hash do link de convite atual (o link em si não fica no banco; veja <see cref="InviteLinks"/>).</summary>
    public byte[]? InviteTokenHash { get; set; }

    /// <summary>A versão do link de consulta (M5), e o hash dele, como no convite.</summary>
    public int LinkVersion { get; set; } = 1;

    public byte[]? LinkTokenHash { get; set; }

    /// <summary>O link de consulta pode ser desligado a qualquer momento (vem ligado).</summary>
    public bool LinkEnabled { get; set; } = true;

    /// <summary>No Racha fixo, o link vale 30 dias a partir daqui (ou da criação), e um admin renova.</summary>
    public DateTimeOffset? LinkRenewedAt { get; set; }

    /// <summary>
    /// Simplificar as dívidas: o app junta as dívidas do grupo para cada pessoa fazer o mínimo de
    /// transferências. Vem ligada; só admin muda (decisão de 21/11/2026).
    /// </summary>
    public bool SimplifyDebts { get; set; } = true;

    /// <summary>
    /// Quando um admin encerrou o Racha rápido com dívidas faltando. Lançar outra conta reabre o
    /// racha. Com tudo pago, o rápido se encerra sozinho, sem precisar disso.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; set; }

    public List<Member> Members { get; } = [];
}

/// <summary>
/// Uma pessoa do racha. Só quem cria precisa ter conta: as outras entram só com o nome
/// (<see cref="UserId"/> vazio) e podem, depois, entrar pelo convite e assumir o próprio nome.
/// </summary>
public sealed class Member
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public Group Group { get; set; } = null!;

    /// <summary>O nome como o grupo conhece a pessoa (pode ser diferente do nome do perfil).</summary>
    public required string Name { get; set; }

    /// <summary>
    /// O nome em minúsculas e com espaços simples, só para não haver duas "Aline" no mesmo racha.
    /// </summary>
    public required string NameKey { get; set; }

    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public bool IsAdmin { get; set; }
    public DateTimeOffset AddedAt { get; set; }

    /// <summary>
    /// A chave Pix de quem não tem conta, informada por um admin com a autorização da pessoa
    /// (rodada 2c). Criptografada, como a das contas; quem tem conta usa a chave do perfil.
    /// </summary>
    public string? PixType { get; set; }

    public string? PixKey { get; set; }

    /// <summary>Quem informou a chave (a tela mostra "informada por").</summary>
    public Guid? PixInformedByMemberId { get; set; }

    public DateTimeOffset? PixInformedAt { get; set; }

    /// <summary>
    /// Quando a chave em que este nome recebe mudou neste racha: a informada trocou ou foi
    /// apagada, ou alguém com chave assumiu ou deixou o nome (veja <see cref="User.PixChangedAt"/>).
    /// </summary>
    public DateTimeOffset? PixChangedAt { get; set; }
}

/// <summary>
/// Uma linha do histórico do racha, que todo mundo do racha vê. Guarda o tipo e os dados do
/// que aconteceu (com os nomes da época); o texto é montado no site.
/// </summary>
public sealed class GroupEvent
{
    public Guid Id { get; set; }

    /// <summary>
    /// A ordem de gravação, contada pelo banco. É ela que ordena o histórico: duas mudanças no
    /// mesmo milissegundo teriam a mesma hora, e a parte final do <see cref="Id"/> é sorteada.
    /// </summary>
    public long Sequence { get; set; }

    public Guid GroupId { get; set; }
    public DateTimeOffset At { get; set; }

    /// <summary>Quem fez (uma pessoa do racha com conta).</summary>
    public Guid? ActorMemberId { get; set; }

    public required string Type { get; set; }

    /// <summary>Os detalhes, em JSON (ex.: {"name":"Bruno"}).</summary>
    public required string Data { get; set; }

    private static readonly JsonSerializerOptions DataJson = new(JsonSerializerDefaults.Web);

    public static GroupEvent Of(Guid groupId, Guid actorMemberId, string type, object data, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        GroupId = groupId,
        At = now,
        ActorMemberId = actorMemberId,
        Type = type,
        Data = JsonSerializer.Serialize(data, DataJson),
    };
}

/// <summary>Os tipos de linha do histórico.</summary>
public static class GroupEventTypes
{
    public const string Created = "created";
    public const string MemberAdded = "member_added";
    public const string MemberRenamed = "member_renamed";
    public const string InviteRenewed = "invite_renewed";

    /// <summary>Alguém entrou pelo convite e assumiu um nome que já estava no racha.</summary>
    public const string MemberClaimed = "member_claimed";

    /// <summary>Alguém entrou pelo convite como pessoa nova ("Não estou na lista").</summary>
    public const string MemberJoined = "member_joined";

    /// <summary>Alguém virou admin: por um admin, ou sozinho (automatic) quando o último admin saiu.</summary>
    public const string AdminGranted = "admin_granted";
    public const string AdminLeft = "admin_left";

    /// <summary>Um admin tirou do racha uma pessoa com conta: ela perde o acesso, e o nome fica.</summary>
    public const string MemberRemoved = "member_removed";

    /// <summary>Um admin tirou do racha um nome sem conta: o nome sai da lista.</summary>
    public const string MemberDeleted = "member_deleted";
    public const string MemberLeft = "member_left";

    /// <summary>Uma conta lançada: o que foi, o total e quem pagou.</summary>
    public const string ExpenseAdded = "expense_added";

    /// <summary>Uma conta editada: o que mudou, campo a campo (sem os valores de cada pessoa).</summary>
    public const string ExpenseChanged = "expense_changed";

    /// <summary>Uma conta apagada, com o total e a parte de cada pessoa, para dar para lançar de novo.</summary>
    public const string ExpenseDeleted = "expense_deleted";

    /// <summary>Quem fez desfez a última mudança da conta (lançar, editar ou apagar).</summary>
    public const string ExpenseUndone = "expense_undone";

    /// <summary>Quem recebeu (ou um admin) marcou que alguém pagou: quem, pra quem e quanto.</summary>
    public const string PaymentRecorded = "payment_recorded";

    /// <summary>Um pagamento marcado por engano foi apagado: a dívida volta.</summary>
    public const string PaymentDeleted = "payment_deleted";

    /// <summary>Quem fez desfez a última mudança do pagamento (marcar ou apagar).</summary>
    public const string PaymentUndone = "payment_undone";

    /// <summary>Um admin ligou ou desligou a simplificação das dívidas.</summary>
    public const string SimplifyChanged = "simplify_changed";

    /// <summary>Um admin encerrou o Racha rápido com dívidas faltando (e quanto faltava).</summary>
    public const string Closed = "closed";

    /// <summary>O primeiro pedido de uma comanda nova (M4+, comanda aberta).</summary>
    public const string TabOpened = "tab_opened";

    /// <summary>Um pedido anotado, mudado, tirado ou desfeito.</summary>
    public const string OrderAdded = "order_added";

    public const string OrderChanged = "order_changed";
    public const string OrderRemoved = "order_removed";
    public const string OrderUndone = "order_undone";

    /// <summary>Fecharam a conta da comanda: os pedidos viraram uma conta.</summary>
    public const string TabClosed = "tab_closed";

    /// <summary>Um admin informou ou apagou a chave Pix de quem não tem conta (sem a chave, só o nome).</summary>
    public const string PixInformed = "pix_informed";

    public const string PixRemoved = "pix_removed";

    /// <summary>O link de consulta ligado ou desligado, ou renovado (no Racha fixo).</summary>
    public const string LinkToggled = "link_toggled";

    public const string LinkRenewed = "link_renewed";

    /// <summary>Um admin gerou um link de consulta novo, e o antigo parou de funcionar.</summary>
    public const string LinkReplaced = "link_replaced";
}
