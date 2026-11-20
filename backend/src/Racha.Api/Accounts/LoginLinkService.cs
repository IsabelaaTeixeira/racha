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

/// <summary>
/// O login pelo e-mail: manda um link de uso único e, quando a pessoa toca nele, entrega a
/// conta daquele e-mail, criando-a se for a primeira vez.
/// </summary>
public sealed partial class LoginLinkService(
    RachaDbContext db,
    TimeProvider time,
    IOptions<AccountsOptions> options,
    ILoginEmailSender emailSender)
{
    /// <summary>
    /// O e-mail em minúsculas e sem espaços nas pontas, ou null se não tiver cara de e-mail
    /// (um @ e um domínio com ponto). Minúsculas evitam duas contas para o mesmo endereço.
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
        var link = new LoginLink
        {
            Id = Guid.CreateVersion7(now),
            Email = email,
            TokenHash = Tokens.Hash(token)!,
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
            await emailSender.SendLoginLinkAsync(email, url, cancellationToken);
        }
        catch (EmailUnavailableException)
        {
            // Um link que nunca foi mandado não fica valendo no banco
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

        // Marca como usado só se ninguém marcou antes: dois toques ao mesmo tempo no mesmo
        // link não abrem duas sessões.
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
        user = new User { Id = Guid.CreateVersion7(now), Email = link.Email, CreatedAt = now };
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

    [GeneratedRegex(@"^[^\s@]{1,64}@[^\s@]+\.[^\s@]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailShape();
}
