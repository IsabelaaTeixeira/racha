using System.Net;
using System.Net.Http.Json;
using Racha.Api.Accounts;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

public sealed class LoginTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Primeiro_login_cria_a_conta_e_abre_uma_sessao_de_30_dias()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        await client.PostAsJsonAsync(Routes.Link, new { email = "nova@exemplo.com" }, cancellationToken);
        var response = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor("nova@exemplo.com") }, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken);
        Assert.True(login!.Created);
        Assert.Equal("nova@exemplo.com", login.User.Email);
        Assert.Null(login.User.Name);

        var cookie = Cookies.SessionCookie(response, "sessao");
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(app.Time.Now.AddDays(30), Cookies.Expires(cookie));

        var me = await client.GetFromJsonAsync<UserResponse>(Routes.Me, cancellationToken);
        Assert.Equal(login.User.Id, me!.Id);
    }

    [Fact]
    public async Task Entrar_de_novo_com_o_mesmo_e_mail_usa_a_mesma_conta()
    {
        await using var app = new RachaApp(database);
        using var phone = app.CreateApiClient();
        using var laptop = app.CreateApiClient();

        var first = await app.LoginAsync(phone, "mesma@exemplo.com");
        var second = await app.LoginAsync(laptop, "MESMA@exemplo.com");

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.User.Id, second.User.Id);
    }

    [Fact]
    public async Task O_link_so_funciona_uma_vez()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.PostAsJsonAsync(Routes.Link, new { email = "uma-vez@exemplo.com" }, cancellationToken);
        var body = new { token = app.Emails.LastTokenFor("uma-vez@exemplo.com") };

        var first = await client.PostAsJsonAsync(Routes.Verify, body, cancellationToken);
        var second = await client.PostAsJsonAsync(Routes.Verify, body, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        var error = await second.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken);
        Assert.Contains("só funciona uma vez", error!.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_link_vence_em_15_minutos()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.PostAsJsonAsync(Routes.Link, new { email = "atrasada@exemplo.com" }, cancellationToken);
        await client.PostAsJsonAsync(Routes.Link, new { email = "a-tempo@exemplo.com" }, cancellationToken);

        app.Time.Advance(TimeSpan.FromMinutes(14));
        var inTime = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor("a-tempo@exemplo.com") }, cancellationToken);
        app.Time.Advance(TimeSpan.FromMinutes(1));
        var late = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor("atrasada@exemplo.com") }, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, inTime.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
    }

    [Fact]
    public async Task Usar_um_link_invalida_os_outros_links_do_mesmo_e_mail()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        const string email = "dois-links@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, cancellationToken);
        var olderToken = app.Emails.LastTokenFor(email);
        await client.PostAsJsonAsync(Routes.Link, new { email }, cancellationToken);
        var newerToken = app.Emails.LastTokenFor(email);

        var newer = await client.PostAsJsonAsync(Routes.Verify, new { token = newerToken }, cancellationToken);
        var older = await client.PostAsJsonAsync(Routes.Verify, new { token = olderToken }, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, newer.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, older.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("isto-nao-e-base64-$$$")]
    public async Task Token_inventado_e_recusado(string token)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.PostAsJsonAsync(Routes.Verify, new { token }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Entrar_de_novo_no_mesmo_aparelho_troca_a_sessao_e_a_antiga_deixa_de_valer()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        const string email = "troca@exemplo.com";

        await client.PostAsJsonAsync(Routes.Link, new { email }, cancellationToken);
        var first = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor(email) }, cancellationToken);
        var oldToken = Cookies.Value(Cookies.SessionCookie(first, "sessao"));
        await app.LoginAsync(client, email);

        using var stolen = app.CreateApiClient();
        stolen.DefaultRequestHeaders.Add("Cookie", $"sessao={oldToken}");
        var response = await stolen.GetAsync(Routes.Me, cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
