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

    /// <summary>Tentativas de um mesmo código; depois, a pessoa pede outro (decisão de 20/11/2026).</summary>
    public int CodeAttemptsPerCode { get; set; } = 5;

    /// <summary>Tentativas erradas de código por e-mail em 24 horas; depois, só o link.</summary>
    public int CodeFailuresPerDay { get; set; } = 10;

    /// <summary>Quantos pedidos de link e de entrada um mesmo IP pode fazer por janela.</summary>
    public int LinkRequestsPerIp { get; set; } = 10;

    /// <summary>
    /// Quantos e-mails de login um mesmo IP pode pedir em 24 horas. O plano do Resend manda 100 por
    /// dia para o site todo: sem isto, uma pessoa só gastaria todos (revisão de 27/12/2026). Sobra
    /// folga para uma rede dividida por muita gente, como a de um bar ou a do celular.
    /// </summary>
    public int LinkRequestsPerIpPerDay { get; set; } = 30;

    public int VerifyRequestsPerIp { get; set; } = 30;

    /// <summary>Quantas vezes um mesmo IP abre ou usa links de convite por janela.</summary>
    public int InviteRequestsPerIp { get; set; } = 60;

    public TimeSpan IpWindow { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Quanto tempo o identificador de uma conta excluída fica guardado: o mesmo prazo das cópias
    /// de segurança, para refazer a exclusão se uma cópia de antes dela for restaurada.
    /// </summary>
    public TimeSpan DeletedAccountRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>De quanto em quanto tempo as sessões, os links e as tentativas vencidas são apagados.</summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromHours(1);
}
