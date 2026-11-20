using System.Collections.Concurrent;
using Microsoft.AspNetCore.WebUtilities;
using Racha.Api.Accounts;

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
    private readonly ConcurrentQueue<(string Recipient, Uri Link)> _sent = new();

    public IReadOnlyCollection<(string Recipient, Uri Link)> Sent => _sent;

    public Task SendLoginLinkAsync(string recipient, Uri link, CancellationToken cancellationToken)
    {
        _sent.Enqueue((recipient, link));
        return Task.CompletedTask;
    }

    /// <summary>
    /// O token do último link mandado para o e-mail (vem no fragmento: #t=...). A API guarda o
    /// e-mail em minúsculas, então a busca ignora maiúsculas.
    /// </summary>
    public string LastTokenFor(string email)
    {
        var link = _sent.Last(s => string.Equals(s.Recipient, email.Trim(), StringComparison.OrdinalIgnoreCase)).Link;
        return QueryHelpers.ParseQuery(link.Fragment.TrimStart('#'))["t"].ToString();
    }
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
