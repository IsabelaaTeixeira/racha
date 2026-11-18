using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Racha.Api.Tests;

public sealed class ConfigTests(WebApplicationFactory<Program> fabrica)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri Documentacao = new("/api/openapi/v1.json", UriKind.Relative);

    [Fact]
    public async Task Documentacao_disponivel_em_desenvolvimento()
    {
        using var cliente = fabrica.CreateClient();

        var resposta = await cliente.GetAsync(Documentacao, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Documentacao_desligada_em_producao()
    {
        using var producao = fabrica.ComConexao(Ambiente.BancoInacessivel, "Production");
        using var cliente = producao.CreateClient();

        var resposta = await cliente.GetAsync(Documentacao, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public void Ambiente_desconhecido_impede_a_api_de_subir()
    {
        using var digitadoErrado = fabrica.WithWebHostBuilder(host => host.UseEnvironment("prod"));

        var erro = Assert.ThrowsAny<Exception>(() => digitadoErrado.CreateClient());

        Assert.Contains("Ambiente desconhecido: 'prod'", Ambiente.Mensagens(erro), StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_conexao_com_o_banco_a_api_nao_sobe()
    {
        using var semConexao = fabrica.ComConexao("", "Production");

        var erro = Assert.ThrowsAny<Exception>(() => semConexao.CreateClient());

        Assert.Contains("ConnectionStrings__Racha", Ambiente.Mensagens(erro), StringComparison.Ordinal);
    }
}
