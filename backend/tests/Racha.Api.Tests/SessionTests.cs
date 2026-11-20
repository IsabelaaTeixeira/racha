using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

public sealed class SessionTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Sem_sessao_a_conta_responde_401()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.GetAsync(Routes.Me, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_sessao_vence_em_30_dias_mesmo_sendo_usada_todo_dia()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await app.LoginAsync(client, "todo-dia@exemplo.com");

        for (var day = 0; day < 29; day++)
        {
            app.Time.Advance(TimeSpan.FromDays(1));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Routes.Me, cancellationToken)).StatusCode);
        }
        app.Time.Advance(TimeSpan.FromDays(1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Routes.Me, cancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Sair_apaga_a_sessao_no_banco_e_nao_so_o_cookie()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        const string email = "sair@exemplo.com";
        await client.PostAsJsonAsync(Routes.Link, new { email }, cancellationToken);
        var verify = await client.PostAsJsonAsync(Routes.Verify, new { token = app.Emails.LastTokenFor(email) }, cancellationToken);
        var token = Cookies.Value(Cookies.SessionCookie(verify, "sessao"));

        var logout = await client.PostAsync(Routes.Logout, null, cancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.True(Cookies.Expires(Cookies.SessionCookie(logout, "sessao")) < app.Time.Now);
        await using var db = database.CreateContext();
        Assert.False(await db.Sessions.AnyAsync(s => s.User.Email == email, cancellationToken));
        using var copy = app.CreateApiClient();
        copy.DefaultRequestHeaders.Add("Cookie", $"sessao={token}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await copy.GetAsync(Routes.Me, cancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Sair_de_todos_os_aparelhos_derruba_todas_as_sessoes_da_pessoa()
    {
        await using var app = new RachaApp(database);
        using var phone = app.CreateApiClient();
        using var laptop = app.CreateApiClient();
        using var someoneElse = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await app.LoginAsync(phone, "todos@exemplo.com");
        await app.LoginAsync(laptop, "todos@exemplo.com");
        await app.LoginAsync(someoneElse, "outra-pessoa@exemplo.com");

        var response = await phone.PostAsync(Routes.LogoutAll, null, cancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync(Routes.Me, cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await laptop.GetAsync(Routes.Me, cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await someoneElse.GetAsync(Routes.Me, cancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Sair_de_todos_sem_sessao_responde_401()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.PostAsync(Routes.LogoutAll, null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task O_nome_e_salvo_sem_os_espacos_das_pontas()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await app.LoginAsync(client, "nome@exemplo.com");

        var response = await client.PatchAsJsonAsync(Routes.Me, new { name = "  Lia  " }, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await client.GetFromJsonAsync<UserResponse>(Routes.Me, cancellationToken);
        Assert.Equal("Lia", me!.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Lia\u0007")]
    [InlineData("Nome comprido demais, com mais de sessenta caracteres para não caber")]
    public async Task Nome_invalido_e_recusado(string name)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await app.LoginAsync(client, $"nome-invalido-{Guid.NewGuid():N}@exemplo.com");

        var response = await client.PatchAsJsonAsync(Routes.Me, new { name }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_limpeza_apaga_sessoes_e_links_vencidos_e_mantem_os_validos()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await app.LoginAsync(client, "limpeza@exemplo.com");
        await client.PostAsJsonAsync(Routes.Link, new { email = "limpeza-pendente@exemplo.com" }, cancellationToken);
        var cleanup = app.Services.GetRequiredService<ExpiredRecordsCleanup>();
        await using var db = database.CreateContext();

        app.Time.Advance(TimeSpan.FromMinutes(20));
        await cleanup.RunOnceAsync(cancellationToken);
        Assert.False(await db.LoginLinks.AnyAsync(l => l.Email.StartsWith("limpeza"), cancellationToken));
        Assert.True(await db.Sessions.AnyAsync(s => s.User.Email == "limpeza@exemplo.com", cancellationToken));

        app.Time.Advance(TimeSpan.FromDays(30));
        await cleanup.RunOnceAsync(cancellationToken);
        Assert.False(await db.Sessions.AnyAsync(s => s.User.Email == "limpeza@exemplo.com", cancellationToken));
    }
}
