using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Racha.Api.Tests;

public sealed class ConfigTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri OpenApiDocument = new("/api/openapi/v1.json", UriKind.Relative);

    [Fact]
    public async Task Documentacao_disponivel_em_desenvolvimento()
    {
        // A documentação não precisa de banco (e o teste não pode tocar no de desenvolvimento)
        using var development = factory.WithConnection(TestEnvironment.UnreachableDatabase);
        using var client = development.CreateClient();

        var response = await client.GetAsync(OpenApiDocument, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Documentacao_desligada_em_producao()
    {
        using var production = factory.WithConnection(TestEnvironment.UnreachableDatabase, "Production");
        using var client = production.CreateClient();

        var response = await client.GetAsync(OpenApiDocument, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void Ambiente_desconhecido_impede_a_api_de_subir()
    {
        using var mistyped = factory.WithWebHostBuilder(host => host.UseEnvironment("prod"));

        Assert.Contains("Ambiente desconhecido: 'prod'", mistyped.StartupError(), StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_conexao_com_o_banco_a_api_nao_sobe()
    {
        using var noConnection = factory.WithConnection("", "Production");

        Assert.Contains("ConnectionStrings__Racha", noConnection.StartupError(), StringComparison.Ordinal);
    }
}
