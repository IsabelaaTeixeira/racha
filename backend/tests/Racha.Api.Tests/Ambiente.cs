using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Racha.Api.Tests;

/// <summary>Atalhos para subir a API nos testes com outra configuração.</summary>
internal static class Ambiente
{
    /// <summary>Nada escuta na porta 1, então a conexão é recusada na hora.</summary>
    public const string BancoInacessivel = "Host=127.0.0.1;Port=1;Database=racha;Username=racha;Password=racha";

    /// <summary>
    /// A API com a conexão trocada. A fonte em memória é a última adicionada, então vale mais
    /// que o appsettings e que a variável de ambiente do CI.
    /// </summary>
    public static WebApplicationFactory<Program> ComConexao(
        this WebApplicationFactory<Program> fabrica, string conexao, string ambiente = "Development") =>
        fabrica.WithWebHostBuilder(host =>
        {
            host.UseEnvironment(ambiente);
            host.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["ConnectionStrings:Racha"] = conexao }));
        });

    /// <summary>As mensagens de um erro e de todos os erros que ele embrulha, numa linha só.</summary>
    public static string Mensagens(Exception erro)
    {
        var mensagens = new List<string>();
        for (Exception? atual = erro; atual is not null; atual = atual.InnerException)
        {
            mensagens.Add(atual.Message);
        }
        return string.Join(" | ", mensagens);
    }
}
