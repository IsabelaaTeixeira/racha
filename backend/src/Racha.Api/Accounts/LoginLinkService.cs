using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Racha.Api.Data;

namespace Racha.Api.Accounts;

public enum LinkRequestResult
{
    Sent,
    TooManyRequests,
}

/// <summary>O resultado de um link usado: a conta (criada agora ou já existente).</summary>
public sealed record LoginResult(User User, bool Created);

public enum CodeOutcome
{
    LoggedIn,
    /// <summary>Errado, vencido, já usado, ou sem pedido pendente: a mesma resposta para tudo.</summary>
    Invalid,
    /// <summary>Tentativas erradas demais nas últimas 24 horas para este e-mail.</summary>
    BlockedForToday,
}

/// <summary>O resultado de um código digitado; <see cref="Login"/> só quando entrou.</summary>
public sealed record CodeResult(CodeOutcome Outcome, LoginResult? Login = null);

/// <summary>
/// O login pelo e-mail: manda um link de uso único e um código de 6 dígitos e, quando a
/// pessoa toca no link ou digita o código, entrega a conta daquele e-mail, criando-a se for
/// a primeira vez.
/// </summary>
public sealed partial class LoginLinkService(
    RachaDbContext db,
    TimeProvider time,
    IOptions<AccountsOptions> options,
    ILoginEmailSender emailSender,
    LoginCodes codes)
{
    /// <summary>
    /// O e-mail em minúsculas e sem espaços nas pontas, ou null se não tiver cara de e-mail
    /// (um @ e um domínio com ponto). Minúsculas evitam duas contas para o mesmo endereço, e só
    /// passam os caracteres de um endereço puro: "x&lt;aline@exemplo.com&gt;" ou "aline@exemplo.com,x"
    /// seriam lidos por um servidor de e-mail como o da Aline, driblando o limite por e-mail.
    /// </summary>
    public static string? NormalizeEmail(string? email)
    {
        var normalized = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > User.EmailMaxLength)
        {
            return null;
        }
        return EmailShape().IsMatch(normalized) ? normalized : null;
    }

    /// <summary>
    /// Manda um link para o e-mail. A resposta é a mesma para quem tem e para quem não tem
    /// conta (a conta nasce no primeiro link usado), então ela não revela quem usa o Racha.
    /// </summary>
    /// <exception cref="EmailUnavailableException">Quando não há como mandar e-mail.</exception>
    public async Task<LinkRequestResult> RequestAsync(string email, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = time.GetUtcNow();
        var windowStart = now - settings.LoginLinkWindow;
        var recent = await db.LoginLinks.CountAsync(
            l => l.Email == email && l.CreatedAt > windowStart, cancellationToken);
        if (recent >= settings.LoginLinksPerEmail)
        {
            return LinkRequestResult.TooManyRequests;
        }

        var token = Tokens.Generate();
        var code = LoginCodes.Generate();
        var id = Guid.CreateVersion7(now);
        var link = new LoginLink
        {
            Id = id,
            Email = email,
            TokenHash = Tokens.Hash(token)!,
            CodeHash = codes.Hash(id, code),
            CreatedAt = now,
            ExpiresAt = now + settings.LoginLinkLifetime,
        };
        db.LoginLinks.Add(link);
        await db.SaveChangesAsync(cancellationToken);

        // O token vai no fragmento (#), que o navegador não manda para nenhum servidor: ele
        // não aparece em logs de acesso nem no cabeçalho Referer.
        var url = new Uri(settings.PublicUrl!, $"/entrar/link#t={token}");
        try
        {
            await emailSender.SendAsync(new LoginEmail(email, url, code, settings.LoginLinkLifetime), cancellationToken);
        }
        catch (EmailUnavailableException)
        {
            // Um pedido que nunca foi mandado não fica valendo no banco
            await db.LoginLinks.Where(l => l.Id == link.Id).ExecuteDeleteAsync(cancellationToken);
            throw;
        }
        return LinkRequestResult.Sent;
    }

    /// <summary>
    /// Usa o link: se o token for de um link válido (não vencido e ainda não usado), marca o
    /// link como usado e devolve a conta. Senão, null. Os outros links pendentes do mesmo
    /// e-mail deixam de valer.
    /// </summary>
    public async Task<LoginResult?> ConsumeAsync(string? token, CancellationToken cancellationToken)
    {
        var hash = Tokens.Hash(token);
        if (hash is null)
        {
            return null;
        }
        var now = time.GetUtcNow();
        var link = await db.LoginLinks.AsNoTracking()
            .SingleOrDefaultAsync(l => l.TokenHash == hash && l.UsedAt == null && l.ExpiresAt > now, cancellationToken);
        if (link is null)
        {
            return null;
        }

        return await CompleteAsync(link, now, cancellationToken);
    }

    /// <summary>
    /// Entra com o código de 6 dígitos do e-mail. Só o código do pedido mais recente e ainda
    /// válido daquele e-mail vale. Cada código aguenta 5 tentativas, e cada e-mail, 10
    /// tentativas erradas em 24 horas (decisões de 20/11/2026); o link continua valendo.
    /// </summary>
    public async Task<CodeResult> ConsumeCodeAsync(string email, string? code, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = time.GetUtcNow();
        var dayStart = now - TimeSpan.FromDays(1);
        var failures = await db.LoginCodeFailures.CountAsync(f => f.Email == email && f.FailedAt > dayStart, cancellationToken);
        if (failures >= settings.CodeFailuresPerDay)
        {
            return new CodeResult(CodeOutcome.BlockedForToday);
        }

        var digits = LoginCodes.Normalize(code);
        var link = digits is null
            ? null
            : await db.LoginLinks.AsNoTracking()
                .Where(l => l.Email == email && l.UsedAt == null && l.ExpiresAt > now)
                .OrderByDescending(l => l.CreatedAt)
                .ThenByDescending(l => l.Id) // desempate fixo: a escolha nunca alterna entre dois pedidos
                .FirstOrDefaultAsync(cancellationToken);
        if (digits is null || link?.CodeHash is null)
        {
            return new CodeResult(CodeOutcome.Invalid);
        }

        // Gasta a tentativa antes de conferir: tentativas ao mesmo tempo não passam de 5
        var reserved = await db.LoginLinks
            .Where(l => l.Id == link.Id && l.CodeAttempts < settings.CodeAttemptsPerCode)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.CodeAttempts, l => l.CodeAttempts + 1), cancellationToken);
        if (reserved == 0)
        {
            return new CodeResult(CodeOutcome.Invalid);
        }

        if (!codes.Matches(link.Id, digits, link.CodeHash))
        {
            db.LoginCodeFailures.Add(new LoginCodeFailure { Id = Guid.CreateVersion7(now), Email = email, FailedAt = now });
            await db.SaveChangesAsync(cancellationToken);
            return new CodeResult(CodeOutcome.Invalid);
        }

        var login = await CompleteAsync(link, now, cancellationToken);
        return login is null ? new CodeResult(CodeOutcome.Invalid) : new CodeResult(CodeOutcome.LoggedIn, login);
    }

    /// <summary>
    /// O fim de um login pelo e-mail (link ou código): marca o pedido como usado, invalida os
    /// outros pendentes do mesmo e-mail e entrega a conta, criando-a se for a primeira vez.
    /// </summary>
    private async Task<LoginResult?> CompleteAsync(LoginLink link, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Marca como usado só se ninguém marcou antes: dois toques ao mesmo tempo no mesmo
        // link (ou o link e o código juntos) não abrem duas sessões.
        var claimed = await db.LoginLinks
            .Where(l => l.Id == link.Id && l.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.UsedAt, now), cancellationToken);
        if (claimed == 0)
        {
            return null;
        }
        await db.LoginLinks
            .Where(l => l.Email == link.Email && l.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.UsedAt, now), cancellationToken);

        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == link.Email, cancellationToken);
        if (user is not null)
        {
            return new LoginResult(user, Created: false);
        }
        user = new User { Id = Guid.CreateVersion7(now), Email = link.Email, CreatedAt = now, TermsAcceptedAt = now };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new LoginResult(user, Created: true);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A conta foi criada ao mesmo tempo por outro login (ex.: pelo Google): usa essa
            db.Entry(user).State = EntityState.Detached;
            var existing = await db.Users.SingleAsync(u => u.Email == link.Email, cancellationToken);
            return new LoginResult(existing, Created: false);
        }
    }

    [GeneratedRegex(
        @"^(?=[^@]{1,64}@)[a-z0-9!#$%&'*+/=?^_`{|}~-]+(\.[a-z0-9!#$%&'*+/=?^_`{|}~-]+)*@([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9-]{0,61}[a-z0-9]\z",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex EmailShape();
}
