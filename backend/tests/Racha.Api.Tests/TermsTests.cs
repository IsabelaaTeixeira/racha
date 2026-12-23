using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>
/// A confirmação dos 18 anos e dos termos de uso (passo 3 da publicação, decisão de 23/12/2026):
/// a frase fica abaixo dos botões que criam a conta, e a API guarda quando a pessoa confirmou.
/// </summary>
public sealed class TermsTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Criar_a_conta_pelo_e_mail_guarda_quando_a_pessoa_aceitou_os_termos()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var created = app.Time.Now;
        var login = await app.LoginAsync(client, "termos@exemplo.com");

        // Entrar de novo outro dia não muda a data da confirmação
        app.Time.Advance(TimeSpan.FromDays(3));
        using var other = app.CreateApiClient();
        await app.LoginAsync(other, "termos@exemplo.com");

        await using var db = database.CreateContext();
        var user = await db.Users.SingleAsync(u => u.Id == login.User.Id, Cancellation);
        Assert.Equal(created, user.TermsAcceptedAt);
    }

    [Fact]
    public async Task Conta_de_antes_da_frase_confirma_ao_dizer_o_nome()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var login = await app.LoginAsync(client, "antiga@exemplo.com");
        await using (var db = database.CreateContext())
        {
            await db.Users.Where(u => u.Id == login.User.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(u => u.TermsAcceptedAt, (DateTimeOffset?)null), Cancellation);
        }

        app.Time.Advance(TimeSpan.FromHours(1));
        var confirmed = app.Time.Now;
        (await client.PatchAsJsonAsync(Routes.Me, new { name = "Antiga" }, Cancellation)).EnsureSuccessStatusCode();
        // Trocar o nome depois não muda a data
        app.Time.Advance(TimeSpan.FromDays(1));
        (await client.PatchAsJsonAsync(Routes.Me, new { name = "Antiga Nova" }, Cancellation)).EnsureSuccessStatusCode();

        await using var check = database.CreateContext();
        var user = await check.Users.SingleAsync(u => u.Id == login.User.Id, Cancellation);
        Assert.Equal(confirmed, user.TermsAcceptedAt);
    }

    [Fact]
    public async Task A_data_da_confirmacao_vai_no_arquivo_dos_dados()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        var created = app.Time.Now;
        await app.LoginAsync(client, "arquivo-termos@exemplo.com");

        var export = await client.GetAsync(new Uri("/api/me/export", UriKind.Relative), Cancellation);
        export.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(await export.Content.ReadAsStringAsync(Cancellation));
        var accepted = json.RootElement.GetProperty("account").GetProperty("termsAcceptedAt").GetDateTimeOffset();
        Assert.Equal(created, accepted);
    }
}
