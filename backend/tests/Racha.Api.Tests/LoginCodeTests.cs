using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>O código de 6 dígitos que vem no e-mail de login, junto com o link.</summary>
public sealed class LoginCodeTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> SendCode(HttpClient client, string email, string code) =>
        client.PostAsJsonAsync(Routes.Code, new { email, code }, Cancellation);

    // Um código certamente errado: o certo mais um
    private static string WrongCode(string code) =>
        ((int.Parse(code, CultureInfo.InvariantCulture) + 1) % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task O_e_mail_traz_o_codigo_no_assunto_e_no_corpo_junto_com_o_link()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        await client.PostAsJsonAsync(Routes.Link, new { email = "assunto@exemplo.com" }, Cancellation);

        var sent = app.Emails.LastFor("assunto@exemplo.com");
        Assert.Matches("^[0-9]{6}$", sent.Code);
        Assert.Equal($"{sent.Code} é o seu código do Racha", sent.Subject);
        Assert.Contains(sent.Code, sent.Body, StringComparison.Ordinal);
        Assert.Contains(sent.Link.ToString(), sent.Body, StringComparison.Ordinal);
        Assert.Contains("15 minutos", sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_codigo_certo_entra_e_abre_a_sessao()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await client.PostAsJsonAsync(Routes.Link, new { email = "codigo@exemplo.com" }, Cancellation);

        var response = await SendCode(client, "codigo@exemplo.com", app.Emails.LastCodeFor("codigo@exemplo.com"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(Cancellation);
        Assert.True(login!.Created);
        Assert.Equal("codigo@exemplo.com", login.User.Email);
        Assert.Contains("httponly", Cookies.SessionCookie(response, "sessao"), StringComparison.OrdinalIgnoreCase);
        var me = await client.GetFromJsonAsync<UserResponse>(Routes.Me, Cancellation);
        Assert.Equal(login.User.Id, me!.Id);
    }

    [Fact]
    public async Task O_codigo_pode_vir_com_espaco_e_o_e_mail_com_maiusculas()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await client.PostAsJsonAsync(Routes.Link, new { email = "espaco@exemplo.com" }, Cancellation);
        var code = app.Emails.LastCodeFor("espaco@exemplo.com");

        var response = await SendCode(client, " Espaco@Exemplo.com ", $"{code[..3]} {code[3..]}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Depois_do_codigo_o_link_do_mesmo_pedido_nao_vale_mais()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "codigo-depois-link@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var token = app.Emails.LastTokenFor(email);

        Assert.Equal(HttpStatusCode.OK, (await SendCode(client, email, app.Emails.LastCodeFor(email))).StatusCode);
        var link = await client.PostAsJsonAsync(Routes.Verify, new { token }, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, link.StatusCode);
    }

    [Fact]
    public async Task Depois_do_link_o_codigo_do_mesmo_pedido_nao_vale_mais()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "link-depois-codigo@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var code = app.Emails.LastCodeFor(email);

        await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor(email) }, Cancellation);
        var response = await SendCode(client, email, code);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Codigo_errado_vencido_ou_sem_pedido_tem_a_mesma_resposta()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await client.PostAsJsonAsync(Routes.Link, new { email = "errado@exemplo.com" }, Cancellation);
        await client.PostAsJsonAsync(Routes.Link, new { email = "vencido@exemplo.com" }, Cancellation);
        var expired = app.Emails.LastCodeFor("vencido@exemplo.com");

        var wrong = await SendCode(client, "errado@exemplo.com", WrongCode(app.Emails.LastCodeFor("errado@exemplo.com")));
        var nobody = await SendCode(client, "ninguem-pediu@exemplo.com", "123456");
        app.Time.Advance(TimeSpan.FromMinutes(15));
        var late = await SendCode(client, "vencido@exemplo.com", expired);

        Assert.All([wrong, nobody, late], r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        var messages = new[] { await ErrorOf(wrong), await ErrorOf(nobody), await ErrorOf(late) };
        Assert.Single(messages.Distinct());
        Assert.Contains("não confere ou já venceu", messages[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task So_o_codigo_do_pedido_mais_recente_vale()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "reenviou@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var older = app.Emails.LastCodeFor(email);
        // O relógio dos testes fica parado: sem andar, os dois pedidos nasceriam no mesmo
        // instante e nenhum seria o mais recente
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var newer = app.Emails.LastCodeFor(email);
        Assert.SkipWhen(older == newer, "Os dois pedidos sortearam o mesmo código (1 chance em 1 milhão)");

        Assert.Equal(HttpStatusCode.BadRequest, (await SendCode(client, email, older)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendCode(client, email, newer)).StatusCode);
    }

    [Fact]
    public async Task O_codigo_de_um_e_mail_nao_entra_em_outro()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await client.PostAsJsonAsync(Routes.Link, new { email = "dona@exemplo.com" }, Cancellation);
        await client.PostAsJsonAsync(Routes.Link, new { email = "outra@exemplo.com" }, Cancellation);
        var code = app.Emails.LastCodeFor("dona@exemplo.com");
        Assert.SkipWhen(code == app.Emails.LastCodeFor("outra@exemplo.com"), "Os dois e-mails sortearam o mesmo código");

        var response = await SendCode(client, "outra@exemplo.com", code);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Na_quinta_tentativa_errada_o_codigo_para_de_valer_mas_o_link_continua()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "cinco@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var code = app.Emails.LastCodeFor(email);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SendCode(client, email, WrongCode(code))).StatusCode);
        }
        var right = await SendCode(client, email, code);
        var link = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor(email) }, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, right.StatusCode);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
    }

    [Fact]
    public async Task Tentativas_ao_mesmo_tempo_nao_passam_de_cinco()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "paralelo@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var code = app.Emails.LastCodeFor(email);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => SendCode(client, email, WrongCode(code))));

        await using var db = database.CreateContext();
        var stored = await db.LoginLinks.SingleAsync(l => l.Email == email, Cancellation);
        Assert.Equal(5, stored.CodeAttempts);
        Assert.Equal(5, await db.LoginCodeFailures.CountAsync(f => f.Email == email, Cancellation));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendCode(client, email, code)).StatusCode);
    }

    [Fact]
    public async Task Dez_erros_no_dia_bloqueiam_o_codigo_ate_o_dia_seguinte_mas_o_link_continua()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "dez@exemplo.com";

        // Dois pedidos com 5 erros cada: 10 erros no dia. O relógio anda 1 minuto antes de cada
        // pedido, para cada um ser o mais recente na sua vez
        for (var request = 0; request < 2; request++)
        {
            app.Time.Advance(TimeSpan.FromMinutes(1));
            await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
            var code = app.Emails.LastCodeFor(email);
            for (var attempt = 0; attempt < 5; attempt++)
            {
                await SendCode(client, email, WrongCode(code));
            }
        }
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var blocked = await SendCode(client, email, app.Emails.LastCodeFor(email));
        var link = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor(email) }, Cancellation);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Contains("tente de novo amanhã", await ErrorOf(blocked), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);

        app.Time.Advance(TimeSpan.FromDays(1));
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var nextDay = await SendCode(client, email, app.Emails.LastCodeFor(email));
        Assert.Equal(HttpStatusCode.OK, nextDay.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public async Task Codigo_fora_do_formato_e_recusado_sem_gastar_tentativa(string code)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var email = $"formato-{Guid.NewGuid():N}@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);

        var response = await SendCode(client, email, code);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = database.CreateContext();
        Assert.Equal(0, (await db.LoginLinks.SingleAsync(l => l.Email == email, Cancellation)).CodeAttempts);
        Assert.False(await db.LoginCodeFailures.AnyAsync(f => f.Email == email, Cancellation));
    }

    [Fact]
    public async Task O_banco_guarda_so_um_hash_do_codigo_com_chave()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "hash-codigo@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        var code = app.Emails.LastCodeFor(email);

        await using var db = database.CreateContext();
        var stored = (await db.LoginLinks.SingleAsync(l => l.Email == email, Cancellation)).CodeHash!;
        Assert.Equal(32, stored.Length);
        // Nem o código, nem um hash dele sem a chave
        Assert.NotEqual(Encoding.UTF8.GetBytes(code), stored);
        Assert.NotEqual(SHA256.HashData(Encoding.UTF8.GetBytes(code)), stored);
    }

    [Fact]
    public async Task A_limpeza_apaga_as_tentativas_erradas_depois_de_24_horas()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        const string email = "limpeza-codigo@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, Cancellation);
        await SendCode(client, email, WrongCode(app.Emails.LastCodeFor(email)));
        var cleanup = app.Services.GetRequiredService<ExpiredRecordsCleanup>();
        await using var db = database.CreateContext();

        app.Time.Advance(TimeSpan.FromHours(23));
        await cleanup.RunOnceAsync(Cancellation);
        Assert.True(await db.LoginCodeFailures.AnyAsync(f => f.Email == email, Cancellation));

        app.Time.Advance(TimeSpan.FromHours(1));
        await cleanup.RunOnceAsync(Cancellation);
        Assert.False(await db.LoginCodeFailures.AnyAsync(f => f.Email == email, Cancellation));
    }
}
