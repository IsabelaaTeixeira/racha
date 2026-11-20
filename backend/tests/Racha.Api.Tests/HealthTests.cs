using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Racha.Api.Tests;

public sealed class HealthTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    // Teste de integração: usa o Postgres de verdade. Em desenvolvimento, o do docker-compose
    // (appsettings.Development.json); no CI, o serviço do job (variável ConnectionStrings__Racha).
    [Fact]
    public async Task Health_com_banco_no_ar_responde_200()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/health", UriKind.Relative), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"status":"ok","database":"ok"}""", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public async Task Health_com_banco_fora_do_ar_responde_503()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var noDatabase = factory.WithConnection(TestEnvironment.UnreachableDatabase);
        using var client = noDatabase.CreateClient();

        var response = await client.GetAsync(new Uri("/api/health", UriKind.Relative), cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(
            """{"status":"error","database":"unreachable"}""",
            await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
