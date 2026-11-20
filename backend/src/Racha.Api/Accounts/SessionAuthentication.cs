using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Racha.Api.Accounts;

/// <summary>
/// O cookie da sessão. Em produção se chama __Host-sessao: com esse prefixo, o navegador só
/// aceita o cookie se ele for Secure, valer para o site inteiro (Path=/) e não ser
/// compartilhado com subdomínios. HttpOnly deixa o cookie fora do alcance de qualquer
/// script; SameSite=Lax manda o cookie quando a pessoa abre um link do Racha (no WhatsApp,
/// no e-mail), mas não em formulários enviados por outros sites.
/// </summary>
public sealed class SessionCookie(IHostEnvironment environment)
{
    // No desenvolvimento o site roda em http://localhost, sem HTTPS: o cookie não pode ser
    // Secure, e por isso também não pode ter o prefixo __Host-.
    private readonly bool _secure = !environment.IsDevelopment();

    public string Name => _secure ? "__Host-sessao" : "sessao";

    public void Append(HttpResponse response, string token, DateTimeOffset expires) =>
        response.Cookies.Append(Name, token, Options(expires));

    public void Delete(HttpResponse response) => response.Cookies.Delete(Name, Options(expires: null));

    private CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = _secure,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true,
    };
}

/// <summary>
/// O esquema de autenticação "Session": lê o cookie, calcula o hash do token e procura a
/// sessão no banco. Assim uma sessão pode ser derrubada a qualquer momento, apagando a linha,
/// o que não daria com o cookie de autenticação padrão do ASP.NET, que guarda tudo dentro do
/// próprio cookie. Sem sessão válida, as rotas protegidas respondem 401 (sem redirecionar).
/// </summary>
public sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionService sessions,
    SessionCookie cookie)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session";
    public const string SessionIdClaim = "sid";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Cookies[cookie.Name];
        if (token is null)
        {
            return AuthenticateResult.NoResult();
        }
        var session = await sessions.FindAsync(token, Context.RequestAborted);
        if (session is null)
        {
            return AuthenticateResult.NoResult();
        }
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, session.UserId.ToString()),
                new Claim(SessionIdClaim, session.Id.ToString()),
            ],
            SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}

/// <summary>Atalhos para ler a conta e a sessão de quem fez o pedido.</summary>
public static class SessionClaims
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    /// <summary>A conta conectada, ou null numa rota aberta a quem não entrou (ex.: o convite).</summary>
    public static Guid? OptionalUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out var id) ? id : null;

    public static Guid? SessionId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(SessionAuthenticationHandler.SessionIdClaim), CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
}
