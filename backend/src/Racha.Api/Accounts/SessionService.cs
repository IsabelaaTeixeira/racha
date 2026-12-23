using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Racha.Api.Data;

namespace Racha.Api.Accounts;

/// <summary>Cria, encontra e derruba sessões.</summary>
public sealed class SessionService(RachaDbContext db, TimeProvider time, IOptions<AccountsOptions> options)
{
    /// <summary>
    /// Trocar a própria chave Pix e excluir a conta pedem um login feito há no máximo 10 minutos
    /// (decisão de 19/11/2026): quem roubasse a sessão não faria nenhuma das duas coisas.
    /// </summary>
    public static readonly TimeSpan RecentLogin = TimeSpan.FromMinutes(10);

    /// <summary>Abre uma sessão nova e devolve o token, que só existe aqui e no cookie.</summary>
    public async Task<(Session Session, string Token)> CreateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var token = Tokens.Generate();
        var session = new Session
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            TokenHash = Tokens.Hash(token)!,
            CreatedAt = now,
            ExpiresAt = now + options.Value.SessionLifetime,
        };
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        return (session, token);
    }

    /// <summary>A sessão válida (não vencida) desse token, ou null.</summary>
    public async Task<Session?> FindAsync(string? token, CancellationToken cancellationToken)
    {
        var hash = Tokens.Hash(token);
        if (hash is null)
        {
            return null;
        }
        var now = time.GetUtcNow();
        return await db.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(s => s.TokenHash == hash && s.ExpiresAt > now, cancellationToken);
    }

    /// <summary>Derruba uma sessão: apaga no banco, não só o cookie.</summary>
    public Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken) =>
        db.Sessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>"Sair de todos os aparelhos": derruba todas as sessões da pessoa.</summary>
    public Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Sessions.Where(s => s.UserId == userId).ExecuteDeleteAsync(cancellationToken);
}
