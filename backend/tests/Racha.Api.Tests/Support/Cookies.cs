using System.Globalization;

namespace Racha.Api.Tests.Support;

/// <summary>Leitura do cabeçalho Set-Cookie das respostas, para conferir os atributos.</summary>
public static class Cookies
{
    public static string SessionCookie(HttpResponseMessage response, string name) =>
        response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith($"{name}=", StringComparison.Ordinal));

    public static string Value(string setCookie) => setCookie.Split(';')[0].Split('=', 2)[1];

    public static DateTimeOffset Expires(string setCookie)
    {
        var part = setCookie.Split(';').Select(p => p.Trim()).Single(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
        return DateTimeOffset.Parse(part["expires=".Length..], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
    }
}
