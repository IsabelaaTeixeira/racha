using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Racha.Api.Tests;

public sealed class HealthTests(WebApplicationFactory<Program> fabrica)
    : IClassFixture<WebApplicationFactory<Program>>
{
    // Teste de integração: usa o Postgres de verdade. Em desenvolvimento, o do docker-compose
    // (appsettings.Development.json); no CI, o serviço do job (variável ConnectionStrings__Racha).
    [Fact]
    public async Task Health_com_banco_no_ar_responde_200()
    {
        var cancelamento = TestContext.Current.CancellationToken;
        using var cliente = fabrica.CreateClient();

        var resposta = await cliente.GetAsync(new Uri("/api/health", UriKind.Relative), cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("""{"status":"ok","database":"ok"}""", await resposta.Content.ReadAsStringAsync(cancelamento));
    }

    [Fact]
    public async Task Health_com_banco_fora_do_ar_responde_503()
    {
        var cancelamento = TestContext.Current.CancellationToken;
        using var semBanco = fabrica.ComConexao(Ambiente.BancoInacessivel);
        using var cliente = semBanco.CreateClient();

        var resposta = await cliente.GetAsync(new Uri("/api/health", UriKind.Relative), cancelamento);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.Equal(
            """{"status":"error","database":"unreachable"}""",
            await resposta.Content.ReadAsStringAsync(cancelamento));
    }
}
