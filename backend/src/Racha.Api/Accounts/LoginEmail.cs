using System.Globalization;
using Racha.Api.Email;

namespace Racha.Api.Accounts;

/// <summary>
/// O e-mail de login: o link e o código de 6 dígitos do mesmo pedido. Um ou outro entra, e
/// usar um invalida os dois. O código serve para entrar em outro aparelho que não o do e-mail
/// e no app instalado do iPhone, que não recebe o link (ele sempre abre no Safari).
/// </summary>
public sealed record LoginEmail(string Recipient, Uri Link, string Code, TimeSpan Lifetime)
{
    /// <summary>
    /// O código vai também no assunto (decisão de 20/11/2026): dá para ver na notificação sem
    /// abrir o e-mail, sabendo que ele aparece também com o celular bloqueado.
    /// </summary>
    public string Subject => $"{Code} é o seu código do Racha";

    public string Body => string.Create(CultureInfo.InvariantCulture, $"""
        Oi!

        Para entrar no Racha, toque no link abaixo ou digite o código {Code} no app.

        {Link}

        O link e o código valem por {(int)Lifetime.TotalMinutes} minutos e só funcionam uma vez. Se não foi você que pediu, é só ignorar este e-mail.
        """);
}

/// <summary>Quem manda o e-mail de login.</summary>
public interface ILoginEmailSender
{
    /// <exception cref="EmailUnavailableException">Quando o e-mail não sai.</exception>
    Task SendAsync(LoginEmail email, CancellationToken cancellationToken);
}

/// <summary>O e-mail não saiu; o motivo decide o que a pessoa lê.</summary>
public sealed class EmailUnavailableException : Exception
{
    public EmailUnavailableException()
        : this(EmailFailure.Off) { }

    public EmailUnavailableException(EmailFailure reason)
        : base("O e-mail não saiu.")
    {
        Reason = reason;
    }

    public EmailUnavailableException(string message)
        : base(message) { }

    public EmailUnavailableException(string message, Exception inner)
        : base(message, inner) { }

    public EmailFailure Reason { get; } = EmailFailure.Off;
}

/// <summary>
/// Só no desenvolvimento: em vez de mandar o e-mail, escreve o assunto (com o código) e o link
/// no terminal da API. Nunca é registrado em produção (há um teste que confere), porque o link
/// e o código são credenciais e não podem ir para os logs.
/// </summary>
public sealed partial class DevelopmentLoginEmailSender(ILogger<DevelopmentLoginEmailSender> logger) : ILoginEmailSender
{
    public Task SendAsync(LoginEmail email, CancellationToken cancellationToken)
    {
        LoginEmailReady(logger, email.Recipient, email.Subject, email.Link);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail de login para {Recipient} (só em desenvolvimento): \"{Subject}\" {Link}")]
    private static partial void LoginEmailReady(ILogger logger, string recipient, string subject, Uri link);
}

/// <summary>
/// Com o envio de e-mail desligado (Email__Enabled=false, como no stack local): pedir um link
/// responde que o envio está indisponível, sem escrever o link nem o código em lugar nenhum.
/// </summary>
public sealed class UnavailableLoginEmailSender : ILoginEmailSender
{
    public Task SendAsync(LoginEmail email, CancellationToken cancellationToken) =>
        throw new EmailUnavailableException(EmailFailure.Off);
}
