using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

public sealed class LoginLinkTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Pedir_link_manda_um_e_mail_com_o_link_do_site_e_o_token_no_fragmento()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = "  Lia@Exemplo.com " }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var sent = Assert.Single(app.Emails.Sent);
        var link = sent.Link;
        Assert.Equal("lia@exemplo.com", sent.Recipient);
        Assert.Equal("https://racha.teste/entrar/link", link.GetLeftPart(UriPartial.Path));
        Assert.Empty(link.Query);
        Assert.StartsWith("#t=", link.Fragment, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_banco_guarda_so_o_hash_do_token()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "hash@exemplo.com";

        await client.PostAsJsonAsync(Routes.Link, new { email }, TestContext.Current.CancellationToken);

        var token = app.Emails.LastTokenFor(email);
        await using var db = database.CreateContext();
        var stored = await db.LoginLinks.SingleAsync(l => l.Email == email, TestContext.Current.CancellationToken);
        Assert.Equal(SHA256.HashData(WebEncoders.Base64UrlDecode(token)), stored.TokenHash);
        Assert.NotEqual(WebEncoders.Base64UrlDecode(token), stored.TokenHash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lia")]
    [InlineData("lia@exemplo")]
    [InlineData("lia @exemplo.com")]
    [InlineData("@exemplo.com")]
    [InlineData("a1<lia@exemplo.com>")]
    public async Task E_mail_sem_cara_de_e_mail_e_recusado(string email)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.PostAsJsonAsync(Routes.Link, new { email }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestContext.Current.CancellationToken);
        Assert.Contains("precisa de um @", error!.Error, StringComparison.Ordinal);
        Assert.Empty(app.Emails.Sent);
    }

    [Fact]
    public async Task A_resposta_e_a_mesma_para_quem_tem_e_para_quem_nao_tem_conta()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await app.LoginAsync(client, "tem-conta@exemplo.com");

        var existing = await client.PostAsJsonAsync(Routes.Link, new { email = "tem-conta@exemplo.com" }, TestContext.Current.CancellationToken);
        var unknown = await client.PostAsJsonAsync(Routes.Link, new { email = "nao-tem@exemplo.com" }, TestContext.Current.CancellationToken);

        Assert.Equal(existing.StatusCode, unknown.StatusCode);
        Assert.Equal(
            await existing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            await unknown.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Mais_de_tres_links_em_15_minutos_para_o_mesmo_e_mail_sao_recusados()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var body = new { email = "insistente@exemplo.com" };
        var cancellationToken = TestContext.Current.CancellationToken;

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(Routes.Link, body, cancellationToken)).StatusCode);
        }
        var fourth = await client.PostAsJsonAsync(Routes.Link, body, cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, fourth.StatusCode);

        app.Time.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(Routes.Link, body, cancellationToken)).StatusCode);
    }
}
