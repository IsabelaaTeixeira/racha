namespace Racha.Api.Email;

/// <summary>Um e-mail de aviso, como o de chave Pix trocada.</summary>
public sealed record NoticeEmail(string Recipient, string Subject, string Body)
{
    /// <summary>O aviso de chave Pix trocada (decisão de 19/11/2026): se não foi a pessoa, ela age rápido.</summary>
    public static NoticeEmail PixChanged(string recipient, string masked) => new(
        recipient,
        "Sua chave Pix mudou",
        $"""
        Oi!

        A chave Pix da sua conta no Racha mudou agora para: {masked}.

        Se foi você, está tudo certo. Se não foi você, entre no Racha, troque a chave de volta e toque em "Sair de todos os aparelhos" no perfil.
        """);
}

/// <summary>Quem manda os e-mails de aviso. Um aviso que não sai não impede a mudança.</summary>
public interface INoticeEmailSender
{
    Task SendAsync(NoticeEmail email, CancellationToken cancellationToken);
}

/// <summary>Só no desenvolvimento: escreve o aviso no terminal da API, como o link de login.</summary>
public sealed partial class DevelopmentNoticeEmailSender(ILogger<DevelopmentNoticeEmailSender> logger) : INoticeEmailSender
{
    public Task SendAsync(NoticeEmail email, CancellationToken cancellationToken)
    {
        NoticeReady(logger, email.Recipient, email.Subject);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail de aviso para {Recipient} (só em desenvolvimento): \"{Subject}\"")]
    private static partial void NoticeReady(ILogger logger, string recipient, string subject);
}

/// <summary>Com o e-mail desligado: o aviso não sai, e o log diz só isso, sem o endereço de ninguém.</summary>
public sealed partial class DisabledNoticeEmailSender(ILogger<DisabledNoticeEmailSender> logger) : INoticeEmailSender
{
    public Task SendAsync(NoticeEmail email, CancellationToken cancellationToken)
    {
        NoticeSkipped(logger, email.Subject);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso por e-mail não enviado (o envio de e-mail está desligado): \"{Subject}\"")]
    private static partial void NoticeSkipped(ILogger logger, string subject);
}

/// <summary>Manda o aviso pelo Resend. Se ele não sair, o motivo já foi para o log, e a mudança segue.</summary>
public sealed class ResendNoticeEmailSender(ResendClient resend) : INoticeEmailSender
{
    public async Task SendAsync(NoticeEmail email, CancellationToken cancellationToken) =>
        _ = await resend.SendAsync(ResendClient.Kind.Notice, email.Recipient, email.Subject, email.Body, cancellationToken);
}
