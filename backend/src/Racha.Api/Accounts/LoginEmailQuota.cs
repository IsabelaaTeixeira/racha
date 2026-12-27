using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Racha.Api.Accounts;

/// <summary>
/// O limite de e-mails de login por IP em 24 horas, somado ao da janela curta. Fica fora do
/// limitador das rotas porque só conta os pedidos com um e-mail válido, e a mensagem é outra:
/// esperar uns minutos não resolve. A contagem fica na memória e recomeça se a API reiniciar.
/// </summary>
public sealed class LoginEmailQuota : IDisposable
{
    private readonly PartitionedRateLimiter<string> _perIp;

    public LoginEmailQuota(IOptions<AccountsOptions> options)
    {
        var permits = options.Value.LinkRequestsPerIpPerDay;
        _perIp = PartitionedRateLimiter.Create<string, string>(ip => RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromDays(1),
            QueueLimit = 0,
        }));
    }

    /// <summary>Conta mais um pedido deste IP; false se ele já fez todos os de hoje.</summary>
    public bool TryUse(HttpContext context)
    {
        using var lease = _perIp.AttemptAcquire(AccountsSetup.IpOf(context));
        return lease.IsAcquired;
    }

    public void Dispose() => _perIp.Dispose();
}
