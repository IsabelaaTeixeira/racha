using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Racha.Api.Tests;

/// <summary>Atalhos para subir a API nos testes com outra configuração.</summary>
internal static class TestEnvironment
{
    /// <summary>Nada escuta na porta 1, então a conexão é recusada na hora.</summary>
    public const string UnreachableDatabase = "Host=127.0.0.1;Port=1;Database=racha;Username=racha;Password=racha";

    /// <summary>
    /// A API com a conexão trocada. A fonte em memória é a última adicionada, então vale mais
    /// que o appsettings e que a variável de ambiente do CI. Sem migrations ao subir: com o
    /// banco fora do ar, elas impediriam a API de subir.
    /// </summary>
    public static WebApplicationFactory<Program> WithConnection(
        this WebApplicationFactory<Program> factory, string connection, string environment = "Development") =>
        factory.WithWebHostBuilder(host =>
        {
            host.UseEnvironment(environment);
            host.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Racha"] = connection,
                        ["Database:MigrateOnStartup"] = "false",
                        ["Accounts:PublicUrl"] = "https://racha.teste",
                        ["Groups:InviteKey"] = Support.TestKeys.Invite,
                        ["Pix:EncryptionKey"] = Support.TestKeys.Pix,
                        ["Email:ResendApiKey"] = Support.TestKeys.Resend,
                        ["Email:From"] = "Racha <avisos@racha.teste>",
                        ["Backup:Endpoint"] = "https://s3.teste.backblazeb2.com",
                        ["Backup:Region"] = "teste",
                        ["Backup:Bucket"] = "racha-teste",
                        ["Backup:KeyId"] = Support.TestKeys.BackupId,
                        ["Backup:Key"] = Support.TestKeys.Backup,
                        ["Authentication:Google:ClientId"] = "",
                        ["Authentication:Google:ClientSecret"] = "",
                    }));
        });

    /// <summary>
    /// Tenta subir a API, que precisa falhar, e devolve o motivo: as mensagens do erro e o que a
    /// API registrou no log ao falhar. O erro que chega ao teste nem sempre traz o motivo:
    /// quando a subida falha, a API descarta os seus serviços, e às vezes o WebApplicationFactory
    /// ainda vai consultá-los depois disso e recebe "objeto descartado" no lugar do erro de
    /// verdade. O log é escrito antes do descarte, então sempre traz o motivo.
    /// </summary>
    public static string StartupError(this WebApplicationFactory<Program> factory)
    {
        var logs = new Support.CapturingLoggerProvider();
        using var watched = factory.WithWebHostBuilder(host => host.ConfigureLogging(logging => logging.AddProvider(logs)));
        var error = Assert.ThrowsAny<Exception>(() => watched.CreateClient());
        return string.Join(" | ", [Messages(error), .. logs.Messages]);
    }

    /// <summary>As mensagens de um erro e de todos os erros que ele embrulha, numa linha só.</summary>
    public static string Messages(Exception error)
    {
        var messages = new List<string>();
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }
        return string.Join(" | ", messages);
    }
}
