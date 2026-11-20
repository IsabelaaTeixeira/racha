using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

public sealed class SecurityTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Pedido_que_muda_dados_sem_o_cabecalho_do_site_e_recusado()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = "csrf@exemplo.com" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(app.Emails.Sent);
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    [InlineData("Sec-Fetch-Site", "same-site")]
    [InlineData("Origin", "https://site-malicioso.example")]
    public async Task Pedido_vindo_de_outro_site_e_recusado(string header, string value)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Routes.Link) { Content = JsonContent.Create(new { email = "csrf@exemplo.com" }) };
        request.Headers.Add(header, value);

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Pedido_do_proprio_site_passa()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Routes.Link) { Content = JsonContent.Create(new { email = "mesmo-site@exemplo.com" }) };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Headers.Add("Origin", "http://localhost");

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Leitura_nao_precisa_do_cabecalho_do_site()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateClient();

        var response = await client.GetFromJsonAsync<ProvidersResponse>(Routes.Providers, TestContext.Current.CancellationToken);

        Assert.False(response!.Google);
    }

    [Fact]
    public async Task Muitos_pedidos_de_link_do_mesmo_IP_sao_barrados()
    {
        await using var app = new RachaApp(database, settings: new Dictionary<string, string?> { ["Accounts:LinkRequestsPerIp"] = "2" });
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = await client.PostAsJsonAsync(Routes.Link, new { email = "ip1@exemplo.com" }, cancellationToken);
        var second = await client.PostAsJsonAsync(Routes.Link, new { email = "ip2@exemplo.com" }, cancellationToken);
        var third = await client.PostAsJsonAsync(Routes.Link, new { email = "ip3@exemplo.com" }, cancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        var error = await third.Content.ReadFromJsonAsync<ErrorResponse>(cancellationToken);
        Assert.Contains("Muitas tentativas", error!.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Em_producao_o_cookie_e_Host_Secure_HttpOnly_e_Lax()
    {
        await using var app = new RachaApp(database, environment: "Production");
        using var client = app.CreateApiClient(https: true);
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.PostAsJsonAsync(Routes.Link, new { email = "producao@exemplo.com" }, cancellationToken);

        var response = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor("producao@exemplo.com") }, cancellationToken);

        var cookie = Cookies.SessionCookie(response, "__Host-sessao");
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Routes.Me, cancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Em_producao_sem_servico_de_e_mail_o_pedido_responde_503_e_nem_o_link_nem_o_codigo_vao_para_o_log()
    {
        await using var app = new RachaApp(database, environment: "Production", captureEmails: false);
        using var client = app.CreateApiClient(https: true);
        var cancellationToken = TestContext.Current.CancellationToken;

        var response = await client.PostAsJsonAsync(Routes.Link, new { email = "sem-email@exemplo.com" }, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.IsType<UnavailableLoginEmailSender>(app.Services.GetRequiredService<ILoginEmailSender>());
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains("/entrar/link", StringComparison.Ordinal) || m.Contains("#t=", StringComparison.Ordinal));
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains("código", StringComparison.Ordinal));
        await using var db = database.CreateContext();
        Assert.False(await db.LoginLinks.AnyAsync(l => l.Email == "sem-email@exemplo.com", cancellationToken));
    }

    [Fact]
    public async Task Em_desenvolvimento_o_link_e_o_codigo_aparecem_no_terminal()
    {
        await using var app = new RachaApp(database, captureEmails: false);
        using var client = app.CreateApiClient();

        await client.PostAsJsonAsync(Routes.Link, new { email = "terminal@exemplo.com" }, TestContext.Current.CancellationToken);

        Assert.IsType<DevelopmentLoginEmailSender>(app.Services.GetRequiredService<ILoginEmailSender>());
        Assert.Contains(app.Logs.Messages, m => m.Contains("https://racha.teste/entrar/link#t=", StringComparison.Ordinal));
        Assert.Contains(app.Logs.Messages, m => System.Text.RegularExpressions.Regex.IsMatch(m, @"\d{6} é o seu código do Racha"));
    }

    [Fact]
    public void Sem_o_endereco_do_site_a_api_nao_sobe()
    {
        using var app = new RachaApp(database, environment: "Production", settings: new Dictionary<string, string?> { ["Accounts:PublicUrl"] = null });

        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());

        Assert.Contains("Accounts__PublicUrl", TestEnvironment.Messages(error), StringComparison.Ordinal);
    }
}
