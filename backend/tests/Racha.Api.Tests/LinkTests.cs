using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Sharing;
using Racha.Api.Tabs;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>O link de consulta: só leitura, sem login, com validade, desligável e com o Pix de quem deve.</summary>
public sealed class LinkTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AlineAndBruno = ["Aline", "Bruno"];

    private const string Today = "2026-11-19";

    private static Uri Url(string path) => new(path, UriKind.Relative);

    /// <summary>A Lia (admin) com a Aline e o Bruno, só com o nome, e a Bia pelo convite; o Anônimo não entrou.</summary>
    private sealed class TestRacha : IAsyncDisposable
    {
        public required RachaApp App { get; init; }
        public required HttpClient Lia { get; init; }
        public required HttpClient Bia { get; init; }
        public required HttpClient Anonymous { get; init; }
        public required GroupResponse Group { get; init; }
        public required string Invite { get; init; }

        public Guid IdOf(string name) => Group.Members.Single(m => m.Name == name).Id;

        public Uri Path(string rest = "") => Url($"/api/groups/{Group.Id}{rest}");

        public async ValueTask DisposeAsync()
        {
            Lia.Dispose();
            Bia.Dispose();
            Anonymous.Dispose();
            await App.DisposeAsync();
        }
    }

    private async Task<TestRacha> RachaAsync(string prefix, string kind = "quick")
    {
        var app = new RachaApp(database);
        var (lia, bia, anonymous) = (app.CreateApiClient(), app.CreateApiClient(), app.CreateApiClient());
        foreach (var (client, name) in new[] { (lia, "Lia"), (bia, "Bia") })
        {
            await app.LoginAsync(client, $"{prefix}-{name.ToLowerInvariant()}@exemplo.com");
            await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        }
        var created = await lia.PostAsJsonAsync(Url("/api/groups"), new { name = "Bar do Zé", kind, people = AlineAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var invite = (await lia.GetFromJsonAsync<InviteResponse>(Url($"/api/groups/{group.Id}/invite"), Cancellation))!.Url.Split("/c/")[1];
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await bia.PostAsJsonAsync(Url($"/api/invites/{invite}/join"), new { name = "Bia" }, Cancellation);
        var full = (await lia.GetFromJsonAsync<GroupResponse>(Url($"/api/groups/{group.Id}"), Cancellation))!;
        return new TestRacha { App = app, Lia = lia, Bia = bia, Anonymous = anonymous, Group = full, Invite = invite };
    }

    private static async Task<LinkResponse> LinkAsync(TestRacha racha, HttpClient? client = null) =>
        (await (client ?? racha.Lia).GetFromJsonAsync<LinkResponse>(racha.Path("/link"), Cancellation))!;

    private static async Task<string> TokenAsync(TestRacha racha) => (await LinkAsync(racha)).Url.Split("/r/")[1];

    /// <summary>Uma conta de R$ 60,00 paga pela Lia, dividida com a Aline: a Aline deve R$ 30,00.</summary>
    private static async Task ExpenseAsync(TestRacha racha)
    {
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        var response = await racha.Lia.PostAsJsonAsync(racha.Path("/expenses"), new
        {
            description = "Pizza",
            date = Today,
            subtotal = 6000,
            serviceFeeBasisPoints = 0,
            split = new { method = "equal", participants = new[] { lia, aline } },
            payment = new { method = "single", payer = lia },
        }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static Task<HttpResponseMessage> OpenAsync(TestRacha racha, string token, string rest = "") =>
        racha.Anonymous.GetAsync(Url($"/api/links/{token}{rest}"), Cancellation);

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Theory]
    [InlineData("quick")]
    [InlineData("ongoing")]
    public async Task Trocar_o_link_faz_o_antigo_parar_de_funcionar(string kind)
    {
        await using var racha = await RachaAsync($"troca-{kind}", kind);
        var old = await TokenAsync(racha);
        Assert.Equal(HttpStatusCode.OK, (await OpenAsync(racha, old)).StatusCode);

        var byBia = await racha.Bia.PostAsync(racha.Path("/link/replace"), null, Cancellation);
        Assert.Equal(HttpStatusCode.Forbidden, byBia.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await OpenAsync(racha, old)).StatusCode);

        var replaced = await racha.Lia.PostAsync(racha.Path("/link/replace"), null, Cancellation);

        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        var token = (await replaced.Content.ReadFromJsonAsync<LinkResponse>(Cancellation))!.Url.Split("/r/")[1];
        Assert.NotEqual(old, token);
        Assert.Equal(token, await TokenAsync(racha));
        Assert.Equal(HttpStatusCode.NotFound, (await OpenAsync(racha, old)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await OpenAsync(racha, token)).StatusCode);
        var history = (await racha.Bia.GetFromJsonAsync<List<HistoryEntryResponse>>(racha.Path("/history"), Cancellation))!;
        Assert.Equal(GroupEventTypes.LinkReplaced, history[0].Type);
        // O convite é outro link: continua o mesmo
        Assert.Equal(racha.Invite, (await racha.Lia.GetFromJsonAsync<InviteResponse>(racha.Path("/invite"), Cancellation))!.Url.Split("/c/")[1]);
    }

    [Fact]
    public async Task Trocar_um_link_desligado_nao_liga_ele()
    {
        await using var racha = await RachaAsync("troca-desligado");
        await racha.Lia.PatchAsJsonAsync(racha.Path("/link"), new { enabled = false }, Cancellation);

        var replaced = await racha.Lia.PostAsync(racha.Path("/link/replace"), null, Cancellation);

        var link = (await replaced.Content.ReadFromJsonAsync<LinkResponse>(Cancellation))!;
        Assert.False(link.Enabled);
        Assert.Equal(HttpStatusCode.NotFound, (await OpenAsync(racha, link.Url.Split("/r/")[1])).StatusCode);
    }

    [Fact]
    public async Task Quem_nao_esta_no_racha_nao_troca_o_link()
    {
        await using var racha = await RachaAsync("troca-fora");
        await racha.App.LoginAsync(racha.Anonymous, "troca-fora-estranho@exemplo.com");

        var response = await racha.Anonymous.PostAsync(racha.Path("/link/replace"), null, Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task O_link_abre_sem_login_e_mostra_quem_deve_quanto()
    {
        await using var racha = await RachaAsync("abre");
        await ExpenseAsync(racha);
        await racha.Lia.PutAsJsonAsync(Url("/api/me/pix"), new { type = PixKeyTypes.Email, value = "lia@exemplo.com" }, Cancellation);

        var link = await LinkAsync(racha);
        var byBia = await LinkAsync(racha, racha.Bia);
        var response = await OpenAsync(racha, link.Url.Split("/r/")[1]);

        Assert.StartsWith("https://racha.teste/r/", link.Url);
        Assert.Equal((true, null, false, true, false), (link.Enabled, link.ExpiresAt, link.Expired, link.CanChange, link.CanRenew));
        Assert.Equal(link.Url, byBia.Url);
        Assert.False(byBia.CanChange);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("noindex, nofollow", response.Headers.GetValues("X-Robots-Tag").Single());
        var view = (await response.Content.ReadFromJsonAsync<LinkViewResponse>(Cancellation))!;
        Assert.Equal(("Bar do Zé", "quick", SettlementStatus.Open, 3000L), (view.Name, view.Kind, view.Status, view.Pending));
        Assert.Contains(view.People, p => p.Name == "Aline");
        var debt = Assert.Single(view.Debts);
        Assert.Equal((racha.IdOf("Aline"), racha.IdOf("Lia"), 3000L, true), (debt.From, debt.To, debt.Amount, debt.ReceiverHasPix));
        Assert.Null(view.Tab);
    }

    [Fact]
    public async Task Quem_e_voce_traz_o_pix_das_dividas_da_pessoa()
    {
        await using var racha = await RachaAsync("quemevoce");
        await ExpenseAsync(racha);
        await racha.Lia.PutAsJsonAsync(Url("/api/me/pix"), new { type = PixKeyTypes.Email, value = "lia@exemplo.com" }, Cancellation);
        var token = await TokenAsync(racha);

        var aline = (await (await OpenAsync(racha, token, $"/pix/{racha.IdOf("Aline")}")).Content.ReadFromJsonAsync<List<LinkPixResponse>>(Cancellation))!;
        var bruno = (await (await OpenAsync(racha, token, $"/pix/{racha.IdOf("Bruno")}")).Content.ReadFromJsonAsync<List<LinkPixResponse>>(Cancellation))!;
        var stranger = await OpenAsync(racha, token, $"/pix/{Guid.NewGuid()}");

        var pix = Assert.Single(aline);
        Assert.Equal((racha.IdOf("Lia"), 3000L, "E-mail · l•••@exemplo.com"), (pix.To, pix.Amount, pix.Masked));
        Assert.Contains("lia@exemplo.com", pix.Payload);
        Assert.Contains("540530.00", pix.Payload);
        Assert.Empty(bruno);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
    }

    [Fact]
    public async Task O_link_avisa_que_a_chave_de_quem_recebe_trocou()
    {
        await using var racha = await RachaAsync("linkaviso");
        await ExpenseAsync(racha);
        await racha.Lia.PutAsJsonAsync(Url("/api/me/pix"), new { type = PixKeyTypes.Email, value = "lia@exemplo.com" }, Cancellation);
        var token = await TokenAsync(racha);
        async Task<DateTimeOffset?> NoticeAsync() => Assert.Single(
            (await (await OpenAsync(racha, token, $"/pix/{racha.IdOf("Aline")}")).Content.ReadFromJsonAsync<List<LinkPixResponse>>(Cancellation))!).ChangedAt;
        var first = await NoticeAsync();

        await racha.Lia.PutAsJsonAsync(Url("/api/me/pix"), new { type = PixKeyTypes.Email, value = "outra@exemplo.com" }, Cancellation);

        Assert.Null(first);
        Assert.Equal(racha.App.Time.Now, await NoticeAsync());
    }

    [Fact]
    public async Task Desligar_o_link_vale_na_hora_e_so_quem_administra_desliga()
    {
        await using var racha = await RachaAsync("desligar");
        var token = await TokenAsync(racha);

        var byBia = await racha.Bia.PatchAsJsonAsync(racha.Path("/link"), new { enabled = false }, Cancellation);
        var off = await racha.Lia.PatchAsJsonAsync(racha.Path("/link"), new { enabled = false }, Cancellation);
        var closed = await OpenAsync(racha, token);
        await racha.Lia.PatchAsJsonAsync(racha.Path("/link"), new { enabled = true }, Cancellation);
        var reopened = await OpenAsync(racha, token);

        Assert.Equal(HttpStatusCode.Forbidden, byBia.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
        Assert.Equal("Esse link não vale mais. Peça um link novo para alguém do racha.", await ErrorOf(closed));
        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
        var history = (await racha.Lia.GetFromJsonAsync<List<HistoryEntryResponse>>(racha.Path("/history"), Cancellation))!;
        Assert.Equal(2, history.Count(e => e.Type == GroupEventTypes.LinkToggled));
    }

    [Fact]
    public async Task No_racha_rapido_o_link_vale_ate_7_dias_depois_de_tudo_pago()
    {
        await using var racha = await RachaAsync("seteDias");
        await ExpenseAsync(racha);
        var token = await TokenAsync(racha);
        racha.App.Time.Advance(TimeSpan.FromDays(2));
        await racha.Lia.PostAsJsonAsync(racha.Path("/payments"), new { from = racha.IdOf("Aline"), to = racha.IdOf("Lia"), amount = 3000 }, Cancellation);
        var paidAt = racha.App.Time.GetUtcNow();

        var link = await LinkAsync(racha);
        racha.App.Time.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        var stillOpen = await OpenAsync(racha, token);
        racha.App.Time.Advance(TimeSpan.FromMinutes(2));
        var expired = await OpenAsync(racha, token);

        Assert.Equal(paidAt + ViewLinkService.QuickValidity, link.ExpiresAt);
        Assert.Equal(HttpStatusCode.OK, stillOpen.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        Assert.True((await LinkAsync(racha)).Expired);
    }

    [Fact]
    public async Task No_racha_fixo_o_link_vale_30_dias_e_quem_administra_renova()
    {
        await using var racha = await RachaAsync("trintaDias", kind: "ongoing");
        var token = await TokenAsync(racha);
        var byBia = await racha.Bia.PostAsync(racha.Path("/link/renew"), null, Cancellation);
        racha.App.Time.Advance(TimeSpan.FromDays(31));

        var expired = await OpenAsync(racha, token);
        // A sessão também vence em 30 dias: a Lia entra de novo
        await racha.App.LoginAsync(racha.Lia, "trintaDias-lia@exemplo.com");
        var renewed = await racha.Lia.PostAsync(racha.Path("/link/renew"), null, Cancellation);
        var open = await OpenAsync(racha, token);

        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byBia.StatusCode);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        var link = (await renewed.Content.ReadFromJsonAsync<LinkResponse>(Cancellation))!;
        Assert.Equal(racha.App.Time.GetUtcNow() + ViewLinkService.OngoingValidity, link.ExpiresAt);
        Assert.True(link.CanRenew);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
    }

    [Fact]
    public async Task So_o_link_do_racha_fixo_se_renova()
    {
        await using var racha = await RachaAsync("renovarRapido");
        var response = await racha.Lia.PostAsync(racha.Path("/link/renew"), null, Cancellation);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task A_comanda_aberta_aparece_no_link_so_para_ler()
    {
        await using var racha = await RachaAsync("comandaLink");
        var lia = racha.IdOf("Lia");
        await racha.Lia.PostAsJsonAsync(racha.Path("/tab/orders"), new { description = "Balde", amount = 4500, consumers = new[] { lia } }, Cancellation);

        var view = (await (await OpenAsync(racha, await TokenAsync(racha))).Content.ReadFromJsonAsync<LinkViewResponse>(Cancellation))!;

        Assert.NotNull(view.Tab);
        Assert.Equal((4500L, lia), (view.Tab!.Total, view.Tab.OpenedById));
        Assert.Equal("Balde", Assert.Single(view.Tab.Orders).Description);
    }

    [Fact]
    public async Task Um_codigo_de_convite_ou_inventado_nao_abre_o_link()
    {
        await using var racha = await RachaAsync("codigoErrado");
        await TokenAsync(racha);

        Assert.Equal(HttpStatusCode.NotFound, (await OpenAsync(racha, racha.Invite)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await OpenAsync(racha, "nao-e-um-codigo")).StatusCode);
        // O link do racha (para copiar) é só de quem está no racha
        Assert.Equal(HttpStatusCode.Unauthorized, (await racha.Anonymous.GetAsync(racha.Path("/link"), Cancellation)).StatusCode);
    }

    [Fact]
    public async Task A_limpeza_apaga_a_chave_informada_quando_o_link_do_racha_rapido_vence()
    {
        await using var racha = await RachaAsync("limpaChave");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        await racha.Lia.PutAsJsonAsync(racha.Path($"/members/{aline}/pix"), new { type = PixKeyTypes.Email, value = "aline@exemplo.com", authorized = true }, Cancellation);
        await ExpenseAsync(racha);
        await racha.Lia.PostAsJsonAsync(racha.Path("/payments"), new { from = aline, to = lia, amount = 3000 }, Cancellation);
        var cleanup = racha.App.Services.GetRequiredService<ExpiredRecordsCleanup>();

        await cleanup.RunOnceAsync(Cancellation);
        await using (var db = database.CreateContext())
        {
            Assert.NotNull((await db.Members.SingleAsync(m => m.Id == aline, Cancellation)).PixKey);
        }
        racha.App.Time.Advance(ViewLinkService.QuickValidity + TimeSpan.FromHours(1));
        await cleanup.RunOnceAsync(Cancellation);

        await using var after = database.CreateContext();
        var member = await after.Members.SingleAsync(m => m.Id == aline, Cancellation);
        Assert.Null(member.PixKey);
        Assert.Null(member.PixInformedByMemberId);
    }
}
