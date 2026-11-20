namespace Racha.Api.Accounts;

/// <summary>Regras das contas e do login, lidas da seção "Accounts" da configuração.</summary>
public sealed class AccountsOptions
{
    public const string Section = "Accounts";

    /// <summary>
    /// O endereço do site, usado para montar o link do e-mail (ex.: https://racha.dev).
    /// Obrigatório: sem ele a API não sobe. Em desenvolvimento é o do Vite.
    /// </summary>
    public Uri? PublicUrl { get; set; }

    /// <summary>Quanto a sessão dura, contado do login. Não renova com o uso.</summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Quanto o link do e-mail vale. Ele também só funciona uma vez.</summary>
    public TimeSpan LoginLinkLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Quantos links um mesmo e-mail pode pedir na janela abaixo.</summary>
    public int LoginLinksPerEmail { get; set; } = 3;

    public TimeSpan LoginLinkWindow { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Quantos pedidos de link e de entrada um mesmo IP pode fazer por janela.</summary>
    public int LinkRequestsPerIp { get; set; } = 10;

    public int VerifyRequestsPerIp { get; set; } = 30;

    public TimeSpan IpWindow { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>De quanto em quanto tempo as sessões e os links vencidos são apagados.</summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromHours(1);
}
