using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Racha.Api.Email;

/// <summary>Por que um e-mail não saiu.</summary>
public enum EmailFailure
{
    /// <summary>O envio de e-mail está desligado.</summary>
    Off,

    /// <summary>Acabou a cota do dia do Resend (100 no plano grátis); volta à meia-noite UTC, 21h em Brasília.</summary>
    DailyLimit,

    /// <summary>Acabou a cota do mês do Resend (3.000 no plano grátis).</summary>
    MonthlyLimit,

    /// <summary>Qualquer outra falha: rede, Resend fora do ar, chave ou domínio recusados.</summary>
    Failed,
}

/// <summary>
/// Manda e-mails em texto simples pela API do Resend. O log de uma falha traz só o tipo de
/// e-mail, o status e o nome do erro: nunca o endereço, o assunto (o do login tem o código), o
/// texto (tem o link) nem a chave.
/// </summary>
public sealed partial class ResendClient(IHttpClientFactory clients, IOptions<EmailOptions> options, ILogger<ResendClient> logger)
{
    public const string HttpClientName = "resend";

    public static readonly Uri Endpoint = new("https://api.resend.com/emails");

    /// <summary>O tipo de e-mail, o único detalhe dele que vai para o log.</summary>
    public enum Kind
    {
        Login,
        Notice,
    }

    /// <returns>null quando o Resend aceitou o e-mail; senão, o motivo da falha.</returns>
    public async Task<EmailFailure?> SendAsync(Kind kind, string to, string subject, string text, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new ResendEmail(
                settings.From!,
                [to],
                subject,
                text,
                string.IsNullOrWhiteSpace(settings.ReplyTo) ? null : settings.ReplyTo)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ResendApiKey);

        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return null;
            }
            var error = await ErrorNameAsync(response, cancellationToken);
            var failure = (response.StatusCode, error) switch
            {
                (HttpStatusCode.TooManyRequests, "daily_quota_exceeded") => EmailFailure.DailyLimit,
                (HttpStatusCode.TooManyRequests, "monthly_quota_exceeded") => EmailFailure.MonthlyLimit,
                _ => EmailFailure.Failed,
            };
            // A cota do mês e a chave ou o domínio recusados só se resolvem mexendo na conta do
            // Resend; o resto passa sozinho
            if (failure == EmailFailure.MonthlyLimit || response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity)
            {
                Refused(logger, kind, (int)response.StatusCode, error);
            }
            else
            {
                NotSent(logger, kind, (int)response.StatusCode, error);
            }
            return failure;
        }
        catch (HttpRequestException exception)
        {
            Unreachable(logger, kind, exception.HttpRequestError);
            return EmailFailure.Failed;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TimedOut(logger, kind);
            return EmailFailure.Failed;
        }
    }

    /// <summary>
    /// O nome do erro que o Resend devolve, como "daily_quota_exceeded". Só passa adiante um nome
    /// com cara de nome: o resto da resposta pode repetir o endereço do destinatário.
    /// </summary>
    private static async Task<string> ErrorNameAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<ResendError>(cancellationToken);
            var name = body?.Name;
            return name is { Length: > 0 and <= 64 } && name.All(c => char.IsAsciiLetterLower(c) || c == '_') ? name : "desconhecido";
        }
        catch (JsonException)
        {
            return "desconhecido";
        }
        catch (NotSupportedException)
        {
            // A resposta não era JSON
            return "desconhecido";
        }
    }

    private sealed record ResendEmail(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string[] To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("reply_to"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReplyTo);

    private sealed record ResendError([property: JsonPropertyName("name")] string? Name);

    [LoggerMessage(Level = LogLevel.Error, Message = "O Resend recusou o e-mail ({Kind}): {Status} {Error}. Confira a chave, o domínio e a cota na conta do Resend.")]
    private static partial void Refused(ILogger logger, Kind kind, int status, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O e-mail ({Kind}) não saiu: o Resend respondeu {Status} {Error}")]
    private static partial void NotSent(ILogger logger, Kind kind, int status, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O e-mail ({Kind}) não saiu: sem conexão com o Resend ({Reason})")]
    private static partial void Unreachable(ILogger logger, Kind kind, HttpRequestError reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O e-mail ({Kind}) não saiu: o Resend demorou demais para responder")]
    private static partial void TimedOut(ILogger logger, Kind kind);
}
