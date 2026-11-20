namespace Racha.Api.Accounts;

/// <summary>Quem manda o e-mail com o link de login.</summary>
public interface ILoginEmailSender
{
    /// <exception cref="EmailUnavailableException">Quando não há como mandar e-mail.</exception>
    Task SendLoginLinkAsync(string recipient, Uri link, CancellationToken cancellationToken);
}

/// <summary>Não há serviço de e-mail configurado.</summary>
public sealed class EmailUnavailableException : Exception
{
    public EmailUnavailableException()
        : base("O envio de e-mail não está configurado.") { }

    public EmailUnavailableException(string message)
        : base(message) { }

    public EmailUnavailableException(string message, Exception inner)
        : base(message, inner) { }
}

/// <summary>
/// Só no desenvolvimento: em vez de mandar o e-mail, escreve o link no terminal da API.
/// Nunca é registrado em produção (há um teste que confere), porque o link é uma credencial
/// e não pode ir para os logs.
/// </summary>
public sealed partial class DevelopmentLoginEmailSender(ILogger<DevelopmentLoginEmailSender> logger) : ILoginEmailSender
{
    public Task SendLoginLinkAsync(string recipient, Uri link, CancellationToken cancellationToken)
    {
        LinkReady(logger, recipient, link);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Link de login para {Recipient} (só em desenvolvimento): {Link}")]
    private static partial void LinkReady(ILogger logger, string recipient, Uri link);
}

/// <summary>
/// Em produção, até o serviço de e-mail ser escolhido (na publicação): pedir um link
/// responde que o envio está indisponível, sem escrever o link em lugar nenhum.
/// </summary>
public sealed class UnavailableLoginEmailSender : ILoginEmailSender
{
    public Task SendLoginLinkAsync(string recipient, Uri link, CancellationToken cancellationToken) =>
        throw new EmailUnavailableException();
}
