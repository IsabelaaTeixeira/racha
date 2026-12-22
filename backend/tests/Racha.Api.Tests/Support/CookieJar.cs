using Microsoft.Net.Http.Headers;

namespace Racha.Api.Tests.Support;

/// <summary>
/// Guarda os cookies entre os pedidos de um cliente de teste, como um navegador, e só tira um
/// cookie quando a API manda apagar.
/// </summary>
/// <remarks>
/// Fica no lugar do HandleCookies do WebApplicationFactory, que usa um CookieContainer. O
/// CookieContainer confere a validade dos cookies pelo relógio de verdade, mas o cookie da
/// sessão vence pelo relógio dos testes (30 dias depois do início dele). Quando a data de hoje
/// passou dessa validade, o CookieContainer começou a jogar fora o cookie de login, e todo
/// pedido com login respondia 401. Aqui o cookie não vence sozinho: quem decide se a sessão
/// venceu é a API, e é isso que os testes conferem.
/// </remarks>
public sealed class CookieJar(TimeProvider time) : DelegatingHandler
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(string Name, string Path), (string Value, bool Secure)> _cookies = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var header = CookieHeaderFor(request.RequestUri!);
        if (header.Length > 0)
        {
            request.Headers.Add(HeaderNames.Cookie, header);
        }
        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues(HeaderNames.SetCookie, out var values)
            && SetCookieHeaderValue.TryParseList([.. values], out var cookies))
        {
            Store(cookies);
        }
        return response;
    }

    private string CookieHeaderFor(Uri uri)
    {
        var https = uri.Scheme == Uri.UriSchemeHttps;
        lock (_gate)
        {
            return string.Join("; ", _cookies
                .Where(c => PathMatches(uri.AbsolutePath, c.Key.Path) && (https || !c.Value.Secure))
                .Select(c => $"{c.Key.Name}={c.Value.Value}"));
        }
    }

    private void Store(IList<SetCookieHeaderValue> cookies)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            foreach (var cookie in cookies)
            {
                // A API sempre manda o Path; sem ele, vale para o site inteiro
                var key = (cookie.Name.ToString(), cookie.Path.HasValue ? cookie.Path.ToString() : "/");
                // Apagar um cookie é mandar o mesmo cookie com a validade no passado
                if (cookie.MaxAge <= TimeSpan.Zero || cookie.Expires <= now)
                {
                    _cookies.Remove(key);
                }
                else
                {
                    _cookies[key] = (cookie.Value.ToString(), cookie.Secure);
                }
            }
        }
    }

    // Como no navegador: o cookie de /api/auth vai para /api/auth e /api/auth/x, não para /api/authx
    private static bool PathMatches(string requestPath, string cookiePath) =>
        requestPath.StartsWith(cookiePath, StringComparison.Ordinal)
        && (requestPath.Length == cookiePath.Length || cookiePath.EndsWith('/') || requestPath[cookiePath.Length] == '/');
}
