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
public sealed class CapturingNoticeEmailSender : Racha.Api.Pix.INoticeEmailSender
{
    private readonly ConcurrentQueue<Racha.Api.Pix.NoticeEmail> _sent = new();

    public IReadOnlyCollection<Racha.Api.Pix.NoticeEmail> Sent => _sent;

    public Task SendAsync(Racha.Api.Pix.NoticeEmail email, CancellationToken cancellationToken)
    {
        _sent.Enqueue(email);
        return Task.CompletedTask;
    }
}
