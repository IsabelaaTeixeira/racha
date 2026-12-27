using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Security;
using Racha.Api.Sharing;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>Admins, tirar alguém do racha, sair e apagar o racha.</summary>
public sealed class AdminTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AlineAndBruno = ["Aline", "Bruno"];

    private static Uri Group(Guid id, string rest = "") => new($"/api/groups/{id}{rest}", UriKind.Relative);

    private static Uri Invite(string token, string rest = "") => new($"/api/invites/{token}{rest}", UriKind.Relative);

    private static async Task SignUpAsync(RachaApp app, HttpClient client, string email, string name)
    {
        await app.LoginAsync(client, email);
        await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
    }

    /// <summary>
    /// O Bar do Zé: a Lia cria (admin) com a Aline e o Bruno; um minuto depois a Bia entra pelo
    /// convite e assume a Aline; mais um minuto e o Caio entra como pessoa nova.
    /// </summary>
    private sealed class Bar : IAsyncDisposable
    {
        public required RachaApp App { get; init; }
        public required HttpClient Lia { get; init; }
        public required HttpClient Bia { get; init; }
        public required HttpClient Caio { get; init; }
        public required GroupResponse Group { get; init; }
        public required string Token { get; init; }

        public Guid IdOf(string name) => Group.Members.Single(m => m.Name == name).Id;

        public async Task<GroupResponse> SeenByAsync(HttpClient client) =>
            (await client.GetFromJsonAsync<GroupResponse>(AdminTests.Group(Group.Id), Cancellation))!;

        public async ValueTask DisposeAsync()
        {
            Lia.Dispose();
            Bia.Dispose();
            Caio.Dispose();
            await App.DisposeAsync();
        }
    }

    private async Task<Bar> BarAsync(string prefix)
    {
        var app = new RachaApp(database);
        var (lia, bia, caio) = (app.CreateApiClient(), app.CreateApiClient(), app.CreateApiClient());
        await SignUpAsync(app, lia, $"{prefix}-lia@exemplo.com", "Lia");
        await SignUpAsync(app, bia, $"{prefix}-bia@exemplo.com", "Bia");
        await SignUpAsync(app, caio, $"{prefix}-caio@exemplo.com", "Caio");
        var created = await lia.PostAsJsonAsync(new Uri("/api/groups", UriKind.Relative), new { name = "Bar do Zé", kind = "quick", people = AlineAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var token = (await lia.GetFromJsonAsync<InviteResponse>(Group(group.Id, "/invite"), Cancellation))!.Url.Split("/c/")[1];
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await bia.PostAsJsonAsync(Invite(token, "/join"), new { memberId = group.Members.Single(m => m.Name == "Aline").Id }, Cancellation);
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await caio.PostAsJsonAsync(Invite(token, "/join"), new { name = "Caio" }, Cancellation);
        var full = (await lia.GetFromJsonAsync<GroupResponse>(Group(group.Id), Cancellation))!;
        return new Bar { App = app, Lia = lia, Bia = bia, Caio = caio, Group = full, Token = token };
    }

    private static async Task<List<HistoryEntryResponse>> HistoryAsync(Bar bar, HttpClient client) =>
        (await client.GetFromJsonAsync<List<HistoryEntryResponse>>(Group(bar.Group.Id, "/history"), Cancellation))!;

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task So_admin_torna_admin_e_so_quem_tem_conta_pode_ser()
    {
        await using var bar = await BarAsync("torna");

        var byMember = await bar.Caio.PostAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Aline")}/admin"), null, Cancellation);
        var noAccount = await bar.Lia.PostAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Bruno")}/admin"), null, Cancellation);
        var granted = await bar.Lia.PostAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Aline")}/admin"), null, Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, noAccount.StatusCode);
        Assert.Contains("Só quem tem conta", await ErrorOf(noAccount), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, granted.StatusCode);
        Assert.True((await bar.SeenByAsync(bar.Bia)).Members.Single(m => m.Name == "Aline").IsAdmin);
        var last = (await HistoryAsync(bar, bar.Lia)).First();
        Assert.Equal(GroupEventTypes.AdminGranted, last.Type);
        Assert.Equal("Aline", last.Data.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Cada_admin_deixa_a_funcao_por_conta_propria_e_so_se_sobrar_outro()
    {
        await using var bar = await BarAsync("deixa");
        var lia = bar.IdOf("Lia");

        var alone = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{lia}/admin"), Cancellation);
        await bar.Lia.PostAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Aline")}/admin"), null, Cancellation);
        var byOther = await bar.Bia.DeleteAsync(Group(bar.Group.Id, $"/members/{lia}/admin"), Cancellation);
        var leaves = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{lia}/admin"), Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, alone.StatusCode);
        Assert.Contains("Só você é admin", await ErrorOf(alone), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, byOther.StatusCode);
        Assert.Contains("Um admin não tira outro admin", await ErrorOf(byOther), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, leaves.StatusCode);
        Assert.False((await bar.SeenByAsync(bar.Lia)).Members.Single(m => m.Id == lia).IsAdmin);
        Assert.Equal(GroupEventTypes.AdminLeft, (await HistoryAsync(bar, bar.Lia)).First().Type);
    }

    [Fact]
    public async Task Tirar_quem_tem_conta_tira_o_acesso_e_o_nome_fica_para_entrar_de_novo()
    {
        await using var bar = await BarAsync("tira-conta");
        var caio = bar.IdOf("Caio");

        var removed = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{caio}"), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bar.Caio.GetAsync(Group(bar.Group.Id), Cancellation)).StatusCode);
        Assert.Empty((await bar.Caio.GetFromJsonAsync<List<GroupSummaryResponse>>(new Uri("/api/groups", UriKind.Relative), Cancellation))!);
        var seen = await bar.SeenByAsync(bar.Lia);
        Assert.False(seen.Members.Single(m => m.Id == caio).HasAccount);
        var entry = (await HistoryAsync(bar, bar.Lia)).First();
        Assert.Equal(GroupEventTypes.MemberRemoved, entry.Type);
        Assert.Equal("Caio", entry.Data.GetProperty("account").GetString());

        // O nome continua no racha, sem conta: dá para entrar de novo assumindo ele
        var back = await bar.Caio.PostAsJsonAsync(Invite(bar.Token, "/join"), new { memberId = caio }, Cancellation);
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
    }

    [Fact]
    public async Task Tirar_alguem_trocando_os_links_faz_os_antigos_pararem_de_funcionar()
    {
        await using var bar = await BarAsync("tira-troca");
        var caio = bar.IdOf("Caio");
        var view = await ViewTokenAsync(bar);

        var removed = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{caio}?replaceLinks=true"), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var back = await bar.Caio.PostAsJsonAsync(Invite(bar.Token, "/join"), new { memberId = caio }, Cancellation);
        Assert.Equal(HttpStatusCode.NotFound, back.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bar.Caio.GetAsync(new Uri($"/api/links/{view}", UriKind.Relative), Cancellation)).StatusCode);
        // Quem ficou no racha vê os links novos, e eles funcionam
        var invite = (await bar.Bia.GetFromJsonAsync<InviteResponse>(Group(bar.Group.Id, "/invite"), Cancellation))!.Url.Split("/c/")[1];
        Assert.Equal(HttpStatusCode.OK, (await bar.Caio.GetAsync(Invite(invite), Cancellation)).StatusCode);
        var newView = await ViewTokenAsync(bar);
        Assert.Equal(HttpStatusCode.OK, (await bar.Caio.GetAsync(new Uri($"/api/links/{newView}", UriKind.Relative), Cancellation)).StatusCode);
        var types = (await HistoryAsync(bar, bar.Lia)).Take(3).Select(e => e.Type).ToHashSet();
        Assert.Equal([GroupEventTypes.MemberRemoved, GroupEventTypes.InviteRenewed, GroupEventTypes.LinkReplaced], types);
    }

    [Fact]
    public async Task Sem_poder_tirar_a_pessoa_os_links_nao_mudam()
    {
        await using var bar = await BarAsync("tira-nao-troca");
        var view = await ViewTokenAsync(bar);

        var response = await bar.Caio.DeleteAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Aline")}?replaceLinks=true"), Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(view, await ViewTokenAsync(bar));
        Assert.Equal(HttpStatusCode.OK, (await bar.Caio.GetAsync(Invite(bar.Token), Cancellation)).StatusCode);
    }

    private static async Task<string> ViewTokenAsync(Bar bar) =>
        (await bar.Lia.GetFromJsonAsync<LinkResponse>(Group(bar.Group.Id, "/link"), Cancellation))!.Url.Split("/r/")[1];

    [Fact]
    public async Task Tirar_um_nome_sem_conta_tira_o_nome_da_lista()
    {
        await using var bar = await BarAsync("tira-nome");

        var removed = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Bruno")}"), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.DoesNotContain((await bar.SeenByAsync(bar.Lia)).Members, m => m.Name == "Bruno");
        var entry = (await HistoryAsync(bar, bar.Lia)).First();
        Assert.Equal(GroupEventTypes.MemberDeleted, entry.Type);
        Assert.Equal("Bruno", entry.Data.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Ninguem_tira_um_admin_nem_a_si_mesmo_e_quem_nao_e_admin_nao_tira_ninguem()
    {
        await using var bar = await BarAsync("nao-tira");
        await bar.Lia.PostAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Aline")}/admin"), null, Cancellation);

        var otherAdmin = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Aline")}"), Cancellation);
        var yourself = await bar.Lia.DeleteAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Lia")}"), Cancellation);
        var notAdmin = await bar.Caio.DeleteAsync(Group(bar.Group.Id, $"/members/{bar.IdOf("Bruno")}"), Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, otherAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, yourself.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, notAdmin.StatusCode);
        Assert.Equal(4, (await bar.SeenByAsync(bar.Lia)).Members.Count);
    }

    [Fact]
    public async Task Quem_sai_deixa_de_ver_o_racha_e_o_nome_fica()
    {
        await using var bar = await BarAsync("sai");
        var caio = bar.IdOf("Caio");

        var left = await bar.Caio.PostAsync(Group(bar.Group.Id, "/leave"), null, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bar.Caio.GetAsync(Group(bar.Group.Id), Cancellation)).StatusCode);
        Assert.False((await bar.SeenByAsync(bar.Lia)).Members.Single(m => m.Id == caio).HasAccount);
        var entry = (await HistoryAsync(bar, bar.Lia)).First();
        Assert.Equal(GroupEventTypes.MemberLeft, entry.Type);
        Assert.Equal(caio, entry.ActorId);
    }

    [Fact]
    public async Task Se_o_ultimo_admin_sai_a_funcao_passa_para_quem_esta_ha_mais_tempo()
    {
        await using var bar = await BarAsync("passa");

        await bar.Lia.PostAsync(Group(bar.Group.Id, "/leave"), null, Cancellation);

        var seen = await bar.SeenByAsync(bar.Bia);
        // A Bia (como Aline) entrou um minuto antes do Caio
        Assert.True(seen.Members.Single(m => m.Name == "Aline").IsAdmin);
        Assert.False(seen.Members.Single(m => m.Name == "Caio").IsAdmin);
        var history = await HistoryAsync(bar, bar.Bia);
        Assert.Equal(GroupEventTypes.AdminGranted, history[0].Type);
        Assert.True(history[0].Data.GetProperty("automatic").GetBoolean());
        Assert.Equal(GroupEventTypes.MemberLeft, history[1].Type);
    }

    [Fact]
    public async Task Sem_ninguem_com_conta_quem_entrar_pelo_convite_vira_admin()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var dani = app.CreateApiClient();
        await SignUpAsync(app, lia, "sozinha-lia@exemplo.com", "Lia");
        await SignUpAsync(app, dani, "sozinha-dani@exemplo.com", "Dani");
        var created = await lia.PostAsJsonAsync(new Uri("/api/groups", UriKind.Relative), new { name = "Viagem", kind = "ongoing", people = AlineAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var token = (await lia.GetFromJsonAsync<InviteResponse>(Group(group.Id, "/invite"), Cancellation))!.Url.Split("/c/")[1];

        await lia.PostAsync(Group(group.Id, "/leave"), null, Cancellation);
        await dani.PostAsJsonAsync(Invite(token, "/join"), new { name = "Dani" }, Cancellation);

        var seen = (await dani.GetFromJsonAsync<GroupResponse>(Group(group.Id), Cancellation))!;
        Assert.True(seen.Members.Single(m => m.Id == seen.You).IsAdmin);
        var history = (await dani.GetFromJsonAsync<List<HistoryEntryResponse>>(Group(group.Id, "/history"), Cancellation))!;
        Assert.Equal(GroupEventTypes.AdminGranted, history[0].Type);
    }

    [Fact]
    public async Task So_admin_apaga_o_racha_e_ele_some_para_todo_mundo()
    {
        await using var bar = await BarAsync("apaga");

        var byMember = await bar.Caio.DeleteAsync(Group(bar.Group.Id), Cancellation);
        var byAdmin = await bar.Lia.DeleteAsync(Group(bar.Group.Id), Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, byAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bar.Lia.GetAsync(Group(bar.Group.Id), Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bar.Bia.GetAsync(Group(bar.Group.Id), Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bar.Caio.GetAsync(Invite(bar.Token), Cancellation)).StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.Members.AnyAsync(m => m.GroupId == bar.Group.Id, Cancellation));
        Assert.False(await db.GroupEvents.AnyAsync(e => e.GroupId == bar.Group.Id, Cancellation));
    }

    [Fact]
    public async Task Quem_nao_esta_no_racha_nao_mexe_em_nada()
    {
        await using var bar = await BarAsync("fora");
        using var stranger = bar.App.CreateApiClient();
        await SignUpAsync(bar.App, stranger, "fora-ze@exemplo.com", "Zé");
        var aline = bar.IdOf("Aline");

        var responses = new[]
        {
            await stranger.PostAsync(Group(bar.Group.Id, $"/members/{aline}/admin"), null, Cancellation),
            await stranger.DeleteAsync(Group(bar.Group.Id, $"/members/{aline}/admin"), Cancellation),
            await stranger.DeleteAsync(Group(bar.Group.Id, $"/members/{aline}"), Cancellation),
            await stranger.PostAsync(Group(bar.Group.Id, "/leave"), null, Cancellation),
            await stranger.DeleteAsync(Group(bar.Group.Id), Cancellation),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        // Lia, Aline (a Bia), Bruno e Caio: nada mudou
        Assert.Equal(4, (await bar.SeenByAsync(bar.Lia)).Members.Count);
    }
}
