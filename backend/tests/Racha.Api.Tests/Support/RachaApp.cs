using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Racha.Api.Accounts;
using Racha.Api.Backup;
using Racha.Api.Email;
using Racha.Api.Security;

namespace Racha.Api.Tests.Support;

/// <summary>
/// A API rodando dentro do teste, ligada ao banco da classe de testes, com o relógio
/// controlável e os e-mails e logs guardados para conferir.
/// </summary>
public sealed class RachaApp(
    TestDatabase database,
    string environment = "Development",
    IReadOnlyDictionary<string, string?>? settings = null,
    bool captureEmails = true,
    bool google = false) : WebApplicationFactory<Program>
{
    public FakeTime Time { get; } = new(new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));

    public CapturingLoginEmailSender Emails { get; } = new();

    /// <summary>Os e-mails de aviso (chave Pix trocada), sempre guardados aqui.</summary>
    public CapturingNoticeEmailSender Notices { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>A API do Resend de mentira, sempre no lugar da de verdade.</summary>
    public FakeResend Resend { get; } = new();

    /// <summary>O Backblaze de mentira, sempre no lugar do de verdade.</summary>
    public FakeBackblaze Backblaze { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, config) =>
        {
            var values = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Racha"] = database.ConnectionString,
                ["Database:MigrateOnStartup"] = "false",
                ["Accounts:PublicUrl"] = "https://racha.teste",
                // Os testes fazem muitos pedidos do mesmo "IP"; o limite por IP tem teste próprio
                ["Accounts:LinkRequestsPerIp"] = "1000",
                ["Accounts:LinkRequestsPerIpPerDay"] = "1000",
                ["Accounts:VerifyRequestsPerIp"] = "1000",
                ["Accounts:InviteRequestsPerIp"] = "1000",
                ["Groups:InviteKey"] = TestKeys.Invite,
                ["Pix:EncryptionKey"] = TestKeys.Pix,
                // Fora do desenvolvimento a API não sobe sem a chave do Resend. No desenvolvimento
                // ela fica vazia, mesmo se os segredos do usuário tiverem uma de verdade, para o
                // link ir para o terminal como sempre
                ["Email:ResendApiKey"] = environment == "Development" ? "" : TestKeys.Resend,
                ["Email:From"] = "Racha <avisos@racha.teste>",
                ["Email:ReplyTo"] = "contato@racha.teste",
                // O destino do backup segue a mesma regra: obrigatório só fora do desenvolvimento
                ["Backup:Endpoint"] = "https://s3.teste.backblazeb2.com",
                ["Backup:Region"] = "teste",
                ["Backup:Bucket"] = "racha-teste",
                ["Backup:KeyId"] = environment == "Development" ? "" : TestKeys.BackupId,
                ["Backup:Key"] = environment == "Development" ? "" : TestKeys.Backup,
                // O Google fica desligado, a não ser nos testes dele: na máquina de quem desenvolve,
                // os segredos do usuário (com o cliente de verdade) também valem nos testes
                ["Authentication:Google:ClientId"] = google ? "cliente-de-teste.apps.googleusercontent.com" : "",
                ["Authentication:Google:ClientSecret"] = google ? "segredo-de-teste" : "",
            };
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            {
                values[key] = value;
            }
            config.AddInMemoryCollection(values);
        });
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<INoticeEmailSender>(Notices);
            services.AddHttpClient(ResendClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Resend);
            services.AddHttpClient(DeletedAccountArchive.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Backblaze);
            // O endereço de login do Google fica fixo: os testes não buscam nada na internet
            services.PostConfigure<OpenIdConnectOptions>(GoogleLogin.SchemeName, options =>
            {
                options.Configuration = new OpenIdConnectConfiguration
                {
                    Issuer = "https://accounts.google.com",
                    AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth",
                    TokenEndpoint = "https://oauth2.googleapis.com/token",
                };
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(options.Configuration);
            });
            if (captureEmails)
            {
                services.RemoveAll<ILoginEmailSender>();
                services.AddSingleton<ILoginEmailSender>(Emails);
            }
        });
    }

    /// <summary>
    /// Um cliente que guarda cookies, como um navegador (ver <see cref="CookieJar"/>), não segue
    /// redirecionamentos e manda o cabeçalho que o site manda (X-Racha), sem o qual os pedidos
    /// que mudam dados são recusados.
    /// </summary>
    public HttpClient CreateApiClient(bool https = false)
    {
        var client = CreateDefaultClient(new Uri(https ? "https://localhost" : "http://localhost"), new CookieJar(Time));
        client.DefaultRequestHeaders.Add(CsrfProtection.HeaderName, "1");
        return client;
    }

    /// <summary>Faz o login completo pelo e-mail: pede o link e usa o token que "chegou".</summary>
    public async Task<LoginResponse> LoginAsync(HttpClient client, string email)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = await client.PostAsJsonAsync(Routes.Link, new { email }, cancellationToken);
        request.EnsureSuccessStatusCode();
        var verify = await client.PostAsJsonAsync(Routes.Verify, new { token = Emails.LastTokenFor(email) }, cancellationToken);
        verify.EnsureSuccessStatusCode();
        return (await verify.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken))!;
    }
}

/// <summary>Os endereços da API usados nos testes.</summary>
public static class TestKeys
{
    public const string Invite = "chave-dos-testes-de-convite-com-mais-de-32-caracteres";

    // 32 bytes em base64, só dos testes
    public const string Pix = "dGVzdGVzLWRvLXJhY2hhLWNoYXZlLXBpeC0zMi1ieXQ=";

    // Com cara de chave do Resend, mas falsa
    public const string Resend = "re_chave_falsa_dos_testes_123";

    // O identificador e a chave do Backblaze, falsos
    public const string BackupId = "identificador-falso-dos-testes";
    public const string Backup = "chave-falsa-do-backup-dos-testes";
}

public static class Routes
{
    public static readonly Uri Providers = new("/api/auth/providers", UriKind.Relative);
    public static readonly Uri Google = new("/api/auth/google", UriKind.Relative);
    public static readonly Uri Link = new("/api/auth/email/link", UriKind.Relative);
    public static readonly Uri Verify = new("/api/auth/email/verify", UriKind.Relative);
    public static readonly Uri Code = new("/api/auth/email/code", UriKind.Relative);
    public static readonly Uri Logout = new("/api/auth/logout", UriKind.Relative);
    public static readonly Uri LogoutAll = new("/api/auth/logout-all", UriKind.Relative);
    public static readonly Uri Me = new("/api/me", UriKind.Relative);
}
