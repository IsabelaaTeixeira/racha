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
/// Um link de login mandado por e-mail. Vale 15 minutos e uma vez só; o banco guarda só o
/// hash do token, como nas sessões.
/// </summary>
public sealed class LoginLink
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required byte[] TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}
