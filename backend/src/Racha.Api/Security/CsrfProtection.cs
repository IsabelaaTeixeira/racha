namespace Racha.Api.Security;

/// <summary>
/// Proteção contra CSRF (um site malicioso fazendo o navegador de alguém agir no Racha com o
/// cookie dessa pessoa). Além do SameSite=Lax do cookie, todo pedido que muda dados precisa:
/// 1. vir do próprio site, segundo o navegador (Sec-Fetch-Site e Origin);
/// 2. trazer o cabeçalho X-Racha, que um formulário de outro site não consegue mandar, e que
///    um script de outro site só mandaria com permissão de CORS, que a API não dá.
/// </summary>
public static class CsrfProtection
{
    public const string HeaderName = "X-Racha";

    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (IsSafeMethod(context.Request.Method) || IsAllowed(context.Request))
            {
                await next(context);
                return;
            }
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(
                new ErrorResponse("Pedido recusado por segurança. Recarregue a página e tente de novo."),
                context.RequestAborted);
        });

    private static bool IsSafeMethod(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);

    private static bool IsAllowed(HttpRequest request)
    {
        // Os navegadores atuais dizem de onde o pedido veio. "none" é a pessoa digitando o
        // endereço ou abrindo um favorito.
        var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
        if (fetchSite.Length > 0 && fetchSite is not ("same-origin" or "none"))
        {
            return false;
        }
        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0 && !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return request.Headers.ContainsKey(HeaderName);
    }
}

/// <summary>O corpo das respostas de erro: uma mensagem pronta para mostrar na tela.</summary>
public sealed record ErrorResponse(string Error);
