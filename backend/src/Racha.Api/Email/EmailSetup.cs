using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using Racha.Api.Accounts;

namespace Racha.Api.Email;

/// <summary>Manda o e-mail de login pelo Resend. Se ele não sair, o pedido de link responde o motivo.</summary>
public sealed class ResendLoginEmailSender(ResendClient resend) : ILoginEmailSender
{
    public async Task SendAsync(LoginEmail email, CancellationToken cancellationToken)
    {
        if (await resend.SendAsync(ResendClient.Kind.Login, email.Recipient, email.Subject, email.Body, cancellationToken) is { } failure)
        {
            throw new EmailUnavailableException(failure);
        }
    }
}

/// <summary>
/// Escolhe quem manda os e-mails. Com a chave do Resend, é ele, em qualquer ambiente. Sem
/// chave, só o desenvolvimento segue, com o link e os avisos no terminal; em produção a API
/// não sobe, a não ser com o envio desligado de propósito (Email__Enabled=false).
/// </summary>
public static class EmailSetup
{
    public static IServiceCollection AddEmail(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddOptions<EmailOptions>()
            .BindConfiguration(EmailOptions.Section)
            .Validate(
                o => !o.Enabled || (environment.IsDevelopment() && string.IsNullOrWhiteSpace(o.ResendApiKey)) || EmailOptions.IsValidKey(o.ResendApiKey),
                "Falta a chave do Resend: defina Email__ResendApiKey (começa com re_). Para não mandar e-mail nenhum, defina Email__Enabled=false.")
            .Validate(
                o => !o.UsesResend || EmailOptions.IsValidAddress(o.From),
                "Falta o remetente dos e-mails: defina Email__From, como Racha <avisos@racha.dev>.")
            .Validate(
                o => string.IsNullOrWhiteSpace(o.ReplyTo) || EmailOptions.IsValidAddress(o.ReplyTo),
                "O endereço de resposta (Email__ReplyTo) não é um e-mail válido.")
            .ValidateOnStart();

        // Sem resposta em 10 segundos, a pessoa recebe o aviso para tentar de novo. O Resend
        // recusa pedidos sem User-Agent. Os cabeçalhos nunca vão para o log, nem mascarados pela
        // metade: o Authorization leva a chave.
        services.AddHttpClient(ResendClient.HttpClientName, http =>
            {
                http.Timeout = TimeSpan.FromSeconds(10);
                http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Racha", "1.0"));
            })
            .RedactLoggedHeaders(_ => true);
        services.AddSingleton<ResendClient>();

        services.AddSingleton<ILoginEmailSender>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<EmailOptions>>().Value;
            if (settings.UsesResend)
            {
                return ActivatorUtilities.CreateInstance<ResendLoginEmailSender>(provider);
            }
            return settings.Enabled && environment.IsDevelopment()
                ? ActivatorUtilities.CreateInstance<DevelopmentLoginEmailSender>(provider)
                : new UnavailableLoginEmailSender();
        });
        services.AddSingleton<INoticeEmailSender>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<EmailOptions>>().Value;
            if (settings.UsesResend)
            {
                return ActivatorUtilities.CreateInstance<ResendNoticeEmailSender>(provider);
            }
            return settings.Enabled && environment.IsDevelopment()
                ? ActivatorUtilities.CreateInstance<DevelopmentNoticeEmailSender>(provider)
                : ActivatorUtilities.CreateInstance<DisabledNoticeEmailSender>(provider);
        });
        return services;
    }
}
