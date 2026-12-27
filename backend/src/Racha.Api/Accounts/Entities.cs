namespace Racha.Api.Accounts;

/// <summary>
/// Uma conta. Nasce no primeiro login (com o Google ou com o link no e-mail); o e-mail é a
/// identidade, sempre guardado em minúsculas. O nome pode faltar logo depois do primeiro
/// login pelo e-mail, até a pessoa dizer como quer aparecer nos rachas.
/// </summary>
public sealed class User
{
    public const int EmailMaxLength = 254;
    public const int NameMaxLength = 60;

    public Guid Id { get; set; }
    public required string Email { get; set; }
    public string? Name { get; set; }

    /// <summary>
    /// O identificador da pessoa no Google ("sub"), depois do primeiro login com o Google. Ele
    /// não muda nem se ela trocar o e-mail da conta Google, então o login continua achando a conta.
    /// </summary>
    public string? GoogleSubject { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Quando a pessoa confirmou que tem 18 anos ou mais e aceitou os termos de uso: a frase fica
    /// logo abaixo dos botões que criam a conta (decisão de 23/12/2026). Null só nas contas
    /// criadas antes da frase existir; elas confirmam ao dizer o nome.
    /// </summary>
    public DateTimeOffset? TermsAcceptedAt { get; set; }

    /// <summary>O tipo da chave Pix da pessoa (veja <see cref="Pix.PixKeyTypes"/>), ou null sem chave.</summary>
    public string? PixType { get; set; }

    /// <summary>A chave Pix, criptografada (<see cref="Pix.PixCrypto"/>): nunca fica aberta no banco.</summary>
    public string? PixKey { get; set; }

    public DateTimeOffset? PixUpdatedAt { get; set; }

    /// <summary>
    /// Quando a chave trocou ou foi apagada, ou null se a pessoa só teve uma. Quem vai pagar vê o
    /// aviso por alguns dias (<see cref="Pix.PixService.ChangeNotice"/>).
    /// </summary>
    public DateTimeOffset? PixChangedAt { get; set; }
}

/// <summary>
/// Uma sessão aberta em um aparelho. O cookie leva o token; o banco guarda só o hash
/// SHA-256 dele, então um vazamento do banco não entrega sessões válidas. Vale 30 dias
/// contados do login, sem renovar com o uso (decisão de 19/11/2026).
/// </summary>
public sealed class Session
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public required byte[] TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>
/// Um pedido de login por e-mail: o link e o código de 6 dígitos mandados juntos. Vale 15
/// minutos e uma vez só (o link ou o código); o banco guarda só o hash do token, como nas
/// sessões, e o hash do código, com a chave de <see cref="LoginCodes"/>.
/// </summary>
public sealed class LoginLink
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required byte[] TokenHash { get; set; }

    /// <summary>Vazio só nos pedidos de antes do código existir.</summary>
    public byte[]? CodeHash { get; set; }

    /// <summary>Quantas vezes o código foi tentado. Na quinta tentativa errada, ele para de valer.</summary>
    public int CodeAttempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>
/// Uma tentativa errada de código. Contadas por e-mail nas últimas 24 horas: na décima, o
/// login por código daquele e-mail fica bloqueado até o dia seguinte (o link continua valendo).
/// </summary>
public sealed class LoginCodeFailure
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public DateTimeOffset FailedAt { get; set; }
}

/// <summary>
/// Uma conta excluída: só o identificador aleatório dela e quando, sem e-mail nem nome. Fica
/// guardada pelo mesmo prazo das cópias de segurança (30 dias), para a exclusão ser refeita se
/// uma cópia de antes dela for restaurada (decisão de 22/12/2026).
/// </summary>
public sealed class DeletedAccount
{
    public Guid UserId { get; set; }
    public DateTimeOffset DeletedAt { get; set; }

    /// <summary>Quando o identificador foi guardado fora do servidor; vazio enquanto o envio não deu certo.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}
