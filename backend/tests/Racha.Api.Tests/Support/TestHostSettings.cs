using System.Runtime.CompilerServices;

namespace Racha.Api.Tests.Support;

/// <summary>Ajustes que valem para todas as APIs que os testes sobem.</summary>
internal static class TestHostSettings
{
    /// <summary>
    /// Cada API de teste observaria os arquivos de configuração (appsettings e os segredos do
    /// usuário) para recarregar se eles mudassem, e cada observação gasta uma instância do
    /// inotify do Linux. Com várias classes de teste em paralelo, o limite padrão (128 por
    /// usuário, somando o VS Code e o navegador) estoura e a API de teste não sobe. Os testes
    /// nunca mudam esses arquivos, então a observação fica desligada.
    /// </summary>
    [ModuleInitializer]
    internal static void DisableConfigurationReload() =>
        Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");

    /// <summary>
    /// Em desenvolvimento, a API aplica as migrations ao subir. Uma API de teste que esquecesse de
    /// apontar para um banco de teste aplicaria as migrations do ramo atual no banco de
    /// desenvolvimento de quem roda os testes (aconteceu: o teste de saúde fazia isso). Desligado
    /// aqui, vale para todas; os bancos de teste são migrados pelo <see cref="TestDatabase"/>.
    /// </summary>
    [ModuleInitializer]
    internal static void DisableMigrateOnStartup() =>
        Environment.SetEnvironmentVariable("Database__MigrateOnStartup", "false");
}
