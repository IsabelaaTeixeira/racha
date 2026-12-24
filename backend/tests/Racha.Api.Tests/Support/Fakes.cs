using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Racha.Api.Accounts;
using Racha.Api.Email;

namespace Racha.Api.Tests.Support;

/// <summary>Um relógio que só anda quando o teste manda.</summary>
public sealed class FakeTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan time) => Now += time;
}

/// <summary>Guarda os e-mails de login em vez de mandar.</summary>
public sealed class CapturingLoginEmailSender : ILoginEmailSender
{
    private readonly ConcurrentQueue<LoginEmail> _sent = new();

    public IReadOnlyCollection<LoginEmail> Sent => _sent;

    public Task SendAsync(LoginEmail email, CancellationToken cancellationToken)
    {
        _sent.Enqueue(email);
        return Task.CompletedTask;
    }

    /// <summary>
    /// O último e-mail de login mandado para o endereço. A API guarda o e-mail em minúsculas,
    /// então a busca ignora maiúsculas.
    /// </summary>
    public LoginEmail LastFor(string email) =>
        _sent.Last(s => string.Equals(s.Recipient, email.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>O token do último link mandado para o e-mail (vem no fragmento: #t=...).</summary>
    public string LastTokenFor(string email) =>
        QueryHelpers.ParseQuery(LastFor(email).Link.Fragment.TrimStart('#'))["t"].ToString();

    /// <summary>O código de 6 dígitos do último e-mail mandado para o endereço.</summary>
    public string LastCodeFor(string email) => LastFor(email).Code;
}

/// <summary>Guarda tudo o que a API escreve nos logs, para conferir o que não pode aparecer.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public IReadOnlyCollection<string> Messages => _messages;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

    public void Dispose() { }

    private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue($"{formatter(state, exception)} {exception}");
    }
}

/// <summary>Guarda os e-mails de aviso em vez de mandar.</summary>
public sealed class CapturingNoticeEmailSender : INoticeEmailSender
{
    private readonly ConcurrentQueue<NoticeEmail> _sent = new();

    public IReadOnlyCollection<NoticeEmail> Sent => _sent;

    public Task SendAsync(NoticeEmail email, CancellationToken cancellationToken)
    {
        _sent.Enqueue(email);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Faz o papel da API do Resend: guarda cada pedido e devolve a resposta combinada. Ela entra
/// no lugar da conexão de verdade em todos os testes, então nenhum teste fala com a internet.
/// </summary>
public sealed class FakeResend : HttpMessageHandler
{
    private readonly ConcurrentQueue<SentRequest> _requests = new();

    public IReadOnlyCollection<SentRequest> Requests => _requests;

    /// <summary>A resposta do Resend; por padrão, e-mail aceito.</summary>
    public Func<HttpResponseMessage> Respond { get; set; } = () => Reply(HttpStatusCode.OK, new { id = "49a3999c-0ce1-4ea6-ab68-afcd6dc2e794" });

    /// <summary>Em vez de responder, a conexão falha com este erro.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Um erro como o Resend devolve, por exemplo 429 com "daily_quota_exceeded".</summary>
    public void RespondWithError(HttpStatusCode status, string name) =>
        Respond = () => Reply(status, new { statusCode = (int)status, name, message = "erro de teste para quem@exemplo.com" });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Enqueue(new SentRequest(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), request.Headers.UserAgent.ToString(), body));
        return Failure is null ? Respond() : throw Failure;
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, object body) =>
        new(status) { Content = JsonContent.Create(body) };

    public sealed record SentRequest(HttpMethod Method, Uri? Uri, string? Authorization, string UserAgent, string Body);
}

/// <summary>
/// Faz o papel do Backblaze: guarda cada pedido e devolve a resposta combinada. Como o Resend de
/// mentira, entra no lugar da conexão de verdade em todos os testes.
/// </summary>
public sealed class FakeBackblaze : HttpMessageHandler
{
    private readonly ConcurrentQueue<SentRequest> _requests = new();

    public IReadOnlyCollection<SentRequest> Requests => _requests;

    /// <summary>A resposta do Backblaze; por padrão, arquivo aceito.</summary>
    public Func<HttpResponseMessage> Respond { get; set; } = () => new HttpResponseMessage(HttpStatusCode.OK);

    /// <summary>Em vez de responder, a conexão falha com este erro.</summary>
    public Exception? Failure { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var authorization = request.Headers.TryGetValues("Authorization", out var values) ? string.Join(",", values) : null;
        _requests.Enqueue(new SentRequest(request.Method, request.RequestUri, authorization, body));
        return Failure is null ? Respond() : throw Failure;
    }

    public sealed record SentRequest(HttpMethod Method, Uri? Uri, string? Authorization, string Body);
}
