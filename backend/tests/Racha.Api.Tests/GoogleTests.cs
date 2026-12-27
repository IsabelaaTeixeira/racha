using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

public sealed class GoogleTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task O_site_so_mostra_o_Google_com_o_cliente_configurado()
    {
        await using var without = new RachaApp(database);
        await using var with = new RachaApp(database, google: true);
        var cancellationToken = TestContext.Current.CancellationToken;

        var off = await without.CreateApiClient().GetFromJsonAsync<ProvidersResponse>(Routes.Providers, cancellationToken);
        var on = await with.CreateApiClient().GetFromJsonAsync<ProvidersResponse>(Routes.Providers, cancellationToken);

        Assert.False(off!.Google);
        Assert.True(on!.Google);
    }

    [Fact]
    public async Task Sem_cliente_a_rota_do_Google_responde_404()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.GetAsync(Routes.Google, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Comecar_o_login_leva_ao_Google_com_PKCE_state_e_nonce()
    {
        await using var app = new RachaApp(database, google: true);
        using var client = app.CreateApiClient();

        var response = await client.GetAsync(Routes.Google, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("https://accounts.google.com/o/oauth2/v2/auth", location.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("cliente-de-teste.apps.googleusercontent.com", query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        // Sem response_mode, vale o padrão do fluxo de código: a resposta volta na query (GET),
        // e não num POST vindo do Google (form_post, o padrão do ASP.NET)
        Assert.False(query.ContainsKey("response_mode"));
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.False(string.IsNullOrEmpty(query["code_challenge"]));
        Assert.False(string.IsNullOrEmpty(query["state"]));
        Assert.False(string.IsNullOrEmpty(query["nonce"]));
        Assert.Equal("select_account", query["prompt"]);
        Assert.Equal("http://localhost/api/auth/google/callback", query["redirect_uri"]);
        Assert.Equal(["openid", "email", "profile"], query["scope"].ToString().Split(' '));
        Assert.DoesNotContain("segredo-de-teste", location.ToString(), StringComparison.Ordinal);

        // Os cookies da ida e volta são Lax: voltam no redirecionamento (GET) vindo do Google
        var cookies = response.Headers.GetValues("Set-Cookie").ToList();
        Assert.Contains(cookies, c => c.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal));
        Assert.Contains(cookies, c => c.StartsWith(".AspNetCore.OpenIdConnect.Nonce.", StringComparison.Ordinal));
        Assert.All(cookies, c => Assert.Contains("samesite=lax", c, StringComparison.OrdinalIgnoreCase));
        Assert.All(cookies, c => Assert.Contains("httponly", c, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Resposta_do_Google_que_nao_confere_volta_para_a_tela_de_entrar_com_erro()
    {
        await using var app = new RachaApp(database, google: true);
        using var client = app.CreateApiClient();

        var response = await client.GetAsync(
            new Uri("/api/auth/google/callback?error=access_denied&state=inventado", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/entrar?erro=google", response.Headers.Location!.OriginalString);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.Contains("sessao=", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Primeiro_login_com_Google_cria_a_conta_com_o_nome_do_Google()
    {
        await using var app = new RachaApp(database, google: true);
        var login = await SignInAsync(app, "sub-nova", "Nova.Google@Gmail.com", verified: true, "Nova Pessoa");

        Assert.NotNull(login);
        Assert.True(login.Created);
        Assert.Equal("nova.google@gmail.com", login.User.Email);
        Assert.Equal("Nova Pessoa", login.User.Name);
        Assert.Equal("sub-nova", login.User.GoogleSubject);
        // A frase dos 18 anos e dos termos fica logo abaixo do botão do Google
        Assert.Equal(app.Time.Now, login.User.TermsAcceptedAt);
    }

    [Fact]
    public async Task Quem_ja_entrou_pelo_e_mail_cai_na_mesma_conta_ao_usar_o_Google()
    {
        await using var app = new RachaApp(database, google: true);
        using var client = app.CreateApiClient();
        var byEmail = await app.LoginAsync(client, "ambos@gmail.com");

        var byGoogle = await SignInAsync(app, "sub-ambos", "ambos@gmail.com", verified: true, "Ambos");

        Assert.False(byGoogle!.Created);
        Assert.Equal(byEmail.User.Id, byGoogle.User.Id);
        Assert.Equal("Ambos", byGoogle.User.Name);
        await using var db = database.CreateContext();
        var stored = await db.Users.SingleAsync(u => u.Id == byEmail.User.Id, TestContext.Current.CancellationToken);
        Assert.Equal("sub-ambos", stored.GoogleSubject);
    }

    [Fact]
    public async Task A_conta_continua_a_mesma_se_a_pessoa_trocar_o_e_mail_no_Google()
    {
        await using var app = new RachaApp(database, google: true);

        var first = await SignInAsync(app, "sub-troca", "antigo@gmail.com", verified: true, "Troca");
        var second = await SignInAsync(app, "sub-troca", "novo@gmail.com", verified: true, "Troca");

        Assert.Equal(first!.User.Id, second!.User.Id);
        Assert.False(second.Created);
    }

    [Fact]
    public async Task E_mail_nao_confirmado_pelo_Google_nao_entra()
    {
        await using var app = new RachaApp(database, google: true);

        var login = await SignInAsync(app, "sub-nao-verificado", "nao-verificado@gmail.com", verified: false, "X");

        Assert.Null(login);
    }

    [Theory]
    [InlineData("Lia", "Lia")]
    [InlineData("  Maria Clara  ", "Maria Clara")]
    [InlineData("Aline Beatriz de Souza Albuquerque Cavalcanti Fernandes Pinheiro", "Aline Beatriz de Souza Albuquerque Cavalcanti Fernandes")]
    [InlineData(null, null)]
    public void O_nome_do_Google_e_encurtado_sem_partir_palavras(string? name, string? expected) =>
        Assert.Equal(expected, GoogleLoginService.ShortName(name));

    private static async Task<LoginResult?> SignInAsync(RachaApp app, string subject, string email, bool verified, string name)
    {
        using var scope = app.Services.CreateScope();
        var google = scope.ServiceProvider.GetRequiredService<GoogleLoginService>();
        return await google.SignInAsync(subject, email, verified, name, TestContext.Current.CancellationToken);
    }
}
