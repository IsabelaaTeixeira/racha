using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>Criar e ver rachas, e as pessoas deles.</summary>
public sealed class GroupTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly Uri Groups = new("/api/groups", UriKind.Relative);

    private static readonly string[] AlineAndBruno = [" Aline ", "Bruno"];
    private static readonly string[] JustAline = ["Aline"];

    private static Uri Group(Guid id, string rest = "") => new($"/api/groups/{id}{rest}", UriKind.Relative);

    // Uma conta com nome, como quem já passou pela tela "Como você quer aparecer nos rachas?"
    private static async Task<UserResponse> SignUpAsync(RachaApp app, HttpClient client, string email, string name)
    {
        await app.LoginAsync(client, email);
        var response = await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        return (await response.Content.ReadFromJsonAsync<UserResponse>(Cancellation))!;
    }

    private static async Task<GroupResponse> CreateAsync(HttpClient client, string name = "Bar do Zé", string kind = "quick", params string[] people)
    {
        var response = await client.PostAsJsonAsync(Groups, new { name, kind, people = people.Length > 0 ? people : ["Aline", "Bruno"] }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
    }

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task Criar_um_racha_poe_quem_criou_como_admin_e_as_outras_pessoas_so_com_o_nome()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "cria@exemplo.com", "Lia");

        var response = await client.PostAsJsonAsync(Groups, new { name = "  Bar   do Zé ", kind = "quick", people = AlineAndBruno }, Cancellation);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var group = (await response.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        Assert.Equal($"/api/groups/{group.Id}", response.Headers.Location!.ToString());
        Assert.Equal("Bar do Zé", group.Name);
        Assert.Equal("quick", group.Kind);
        Assert.Equal(["Aline", "Bruno", "Lia"], group.Members.Select(m => m.Name));
        var you = Assert.Single(group.Members, m => m.Id == group.You);
        Assert.Equal("Lia", you.Name);
        Assert.True(you.IsAdmin);
        Assert.True(you.HasAccount);
        Assert.All(group.Members.Where(m => m.Id != group.You), m => Assert.False(m.HasAccount || m.IsAdmin));
    }

    [Fact]
    public async Task O_racha_fixo_e_criado_como_fixo()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "fixo@exemplo.com", "Lia");

        var group = await CreateAsync(client, "Viagem", "ongoing");

        Assert.Equal("ongoing", group.Kind);
    }

    [Theory]
    [InlineData("", "quick", new[] { "Aline" }, "nome do racha")]
    [InlineData("Bar", "festa", new[] { "Aline" }, "rápido e racha fixo")]
    [InlineData("Bar", "quick", new string[0], "mais uma pessoa")]
    [InlineData("Bar", "quick", new[] { "Aline", " aline " }, "Já tem aline no racha")]
    [InlineData("Bar", "quick", new[] { "lia" }, "Já tem lia no racha")]
    [InlineData("Bar", "quick", new[] { "" }, "de 1 a 60")]
    public async Task Racha_com_dados_errados_e_recusado_com_o_motivo(string name, string kind, string[] people, string reason)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, $"errado-{Guid.NewGuid():N}@exemplo.com", "Lia");

        var response = await client.PostAsJsonAsync(Groups, new { name, kind, people }, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(reason, await ErrorOf(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quem_ainda_nao_disse_o_nome_nao_cria_racha()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await app.LoginAsync(client, "sem-nome@exemplo.com");

        var response = await client.PostAsJsonAsync(Groups, new { name = "Bar", kind = "quick", people = JustAline }, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("como você quer aparecer nos rachas", await ErrorOf(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_racha_tem_no_maximo_50_pessoas()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "cheio@exemplo.com", "Lia");
        var fortyNine = Enumerable.Range(1, 49).Select(i => $"Pessoa {i}").ToArray();

        var full = await CreateAsync(client, "Festa", "quick", fortyNine);
        var tooMany = await client.PostAsJsonAsync(Groups, new { name = "Festa 2", kind = "quick", people = fortyNine.Append("Pessoa 50") }, Cancellation);
        var addOne = await client.PostAsJsonAsync(Group(full.Id, "/members"), new { name = "Mais uma" }, Cancellation);

        Assert.Equal(50, full.Members.Count);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, addOne.StatusCode);
        Assert.Contains("até 50 pessoas", await ErrorOf(addOne), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lista_mostra_so_os_rachas_da_conta_do_mais_novo_para_o_mais_velho()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var bia = app.CreateApiClient();
        await SignUpAsync(app, lia, "lista-lia@exemplo.com", "Lia");
        await SignUpAsync(app, bia, "lista-bia@exemplo.com", "Bia");

        var bar = await CreateAsync(lia, "Bar");
        app.Time.Advance(TimeSpan.FromMinutes(1));
        var trip = await CreateAsync(lia, "Viagem", "ongoing", "Aline", "Bruno", "Carla");
        await CreateAsync(bia, "Da Bia");

        var list = (await lia.GetFromJsonAsync<List<GroupSummaryResponse>>(Groups, Cancellation))!;

        Assert.Equal([trip.Id, bar.Id], list.Select(g => g.Id));
        Assert.Equal(new GroupSummaryResponse(trip.Id, "Viagem", "ongoing", 4, 0, 0, SettlementStatus.Open), list[0]);
    }

    [Fact]
    public async Task Racha_de_outra_pessoa_responde_igual_a_racha_que_nao_existe()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var stranger = app.CreateApiClient();
        await SignUpAsync(app, lia, "dona@exemplo.com", "Lia");
        await SignUpAsync(app, stranger, "estranho@exemplo.com", "Zé");
        var group = await CreateAsync(lia);

        var other = await stranger.GetAsync(Group(group.Id), Cancellation);
        var missing = await stranger.GetAsync(Group(Guid.NewGuid()), Cancellation);
        var history = await stranger.GetAsync(Group(group.Id, "/history"), Cancellation);
        var add = await stranger.PostAsJsonAsync(Group(group.Id, "/members"), new { name = "Intruso" }, Cancellation);
        var rename = await stranger.PatchAsJsonAsync(Group(group.Id, $"/members/{group.You}"), new { name = "Outro" }, Cancellation);

        Assert.All([other, missing, history, add, rename], r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal(await ErrorOf(missing), await ErrorOf(other));
    }

    [Fact]
    public async Task Sem_login_os_rachas_respondem_401()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.GetAsync(Groups, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Qualquer_pessoa_do_racha_acrescenta_alguem_sem_repetir_nome()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "acrescenta@exemplo.com", "Lia");
        var group = await CreateAsync(client);

        var added = await client.PostAsJsonAsync(Group(group.Id, "/members"), new { name = " Carla " }, Cancellation);
        var repeated = await client.PostAsJsonAsync(Group(group.Id, "/members"), new { name = "carla" }, Cancellation);

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var carla = (await added.Content.ReadFromJsonAsync<MemberResponse>(Cancellation))!;
        Assert.Equal(new MemberResponse(carla.Id, "Carla", false, false), carla);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.Contains("Já tem carla no racha", await ErrorOf(repeated), StringComparison.Ordinal);
        var detail = await client.GetFromJsonAsync<GroupResponse>(Group(group.Id), Cancellation);
        Assert.Contains(detail!.Members, m => m.Name == "Carla");
    }

    [Fact]
    public async Task O_nome_de_quem_nao_tem_conta_qualquer_um_corrige_e_o_proprio_cada_um_muda()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "corrige@exemplo.com", "Lia");
        var group = await CreateAsync(client, "Bar", "quick", "Dieog", "Aline");
        var dieog = group.Members.Single(m => m.Name == "Dieog");

        var fixedName = await client.PatchAsJsonAsync(Group(group.Id, $"/members/{dieog.Id}"), new { name = "Diego" }, Cancellation);
        var taken = await client.PatchAsJsonAsync(Group(group.Id, $"/members/{dieog.Id}"), new { name = "ALINE" }, Cancellation);
        var own = await client.PatchAsJsonAsync(Group(group.Id, $"/members/{group.You}"), new { name = "Lia M." }, Cancellation);

        Assert.Equal(HttpStatusCode.OK, fixedName.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        // O nome no racha muda; o do perfil, não
        var me = await client.GetFromJsonAsync<UserResponse>(Routes.Me, Cancellation);
        Assert.Equal("Lia", me!.Name);
    }

    [Fact]
    public async Task O_nome_de_outra_pessoa_com_conta_so_ela_muda()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var bia = app.CreateApiClient();
        await SignUpAsync(app, lia, "conta-lia@exemplo.com", "Lia");
        var biaUser = await SignUpAsync(app, bia, "conta-bia@exemplo.com", "Bia");
        var group = await CreateAsync(lia, "Bar", "quick", "Bia");
        // A Bia assume o próprio nome (o convite, que faz isso, vem no próximo PR)
        await using (var db = database.CreateContext())
        {
            await db.Members.Where(m => m.GroupId == group.Id && m.Name == "Bia")
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.UserId, biaUser.Id), Cancellation);
        }
        var biaMember = group.Members.Single(m => m.Name == "Bia");

        var byLia = await lia.PatchAsJsonAsync(Group(group.Id, $"/members/{biaMember.Id}"), new { name = "Beatriz" }, Cancellation);
        var byBia = await bia.PatchAsJsonAsync(Group(group.Id, $"/members/{biaMember.Id}"), new { name = "Beatriz" }, Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, byLia.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byBia.StatusCode);
    }

    [Fact]
    public async Task Pessoa_de_outro_racha_nao_e_encontrada()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "outro-racha@exemplo.com", "Lia");
        var first = await CreateAsync(client, "Um");
        var second = await CreateAsync(client, "Dois");
        var aline = first.Members.Single(m => m.Name == "Aline");

        var response = await client.PatchAsJsonAsync(Group(second.Id, $"/members/{aline.Id}"), new { name = "Aline Paula" }, Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task O_historico_registra_quem_criou_acrescentou_e_corrigiu_do_mais_novo_para_o_mais_velho()
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();
        await SignUpAsync(app, client, "historico@exemplo.com", "Lia");
        var group = await CreateAsync(client, "Bar", "quick", "Aline", "Dieog");
        var dieog = group.Members.Single(m => m.Name == "Dieog");
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await client.PostAsJsonAsync(Group(group.Id, "/members"), new { name = "Carla" }, Cancellation);
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await client.PatchAsJsonAsync(Group(group.Id, $"/members/{dieog.Id}"), new { name = "Diego" }, Cancellation);

        var history = (await client.GetFromJsonAsync<List<HistoryEntryResponse>>(Group(group.Id, "/history"), Cancellation))!;

        Assert.Equal([GroupEventTypes.MemberRenamed, GroupEventTypes.MemberAdded, GroupEventTypes.Created], history.Select(e => e.Type));
        Assert.All(history, e => Assert.Equal(group.You, e.ActorId));
        Assert.Equal(["Aline", "Dieog"], history[2].Data.GetProperty("people").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal("Carla", history[1].Data.GetProperty("name").GetString());
        Assert.Equal("Dieog", history[0].Data.GetProperty("from").GetString());
        Assert.Equal("Diego", history[0].Data.GetProperty("to").GetString());
        Assert.Equal(dieog.Id, history[0].Data.GetProperty("memberId").GetGuid());
    }

    [Fact]
    public void Os_nomes_sao_limpos_e_a_chave_ignora_maiusculas()
    {
        Assert.Equal("Aline Paula", MemberNames.Normalize("  Aline \t  Paula ", 60));
        Assert.Null(MemberNames.Normalize("   ", 60));
        Assert.Null(MemberNames.Normalize(new string('a', 61), 60));
        Assert.Null(MemberNames.Normalize("Aline\u0001", 60));
        Assert.Equal(MemberNames.Key("ALINE"), MemberNames.Key("aline"));
    }

    [Theory]
    [InlineData("Al\u200Bine", "Aline")] // espaço de largura zero
    [InlineData("\u202EenilA\u202C", "enilA")] // inverte a ordem das letras na tela
    [InlineData("A\u200Dline", "Aline")] // a emenda dos emojis, fora de um emoji
    [InlineData("Aline\u200D", "Aline")]
    [InlineData("Aline\u00AD", "Aline")] // hífen invisível
    [InlineData("Aline\u3164", "Aline")] // letra coreana em branco
    [InlineData("Aline\u2800", "Aline")] // braille em branco
    [InlineData("Aline \u200B Paula", "Aline Paula")]
    [InlineData("\u200B\u3164", null)]
    [InlineData("Família 👨‍👩‍👧", "Família 👨‍👩‍👧")]
    [InlineData("Aline 👩🏽‍⚕️", "Aline 👩🏽‍⚕️")]
    [InlineData("Bia ❤️‍🔥", "Bia ❤️‍🔥")]
    public void Letras_invisiveis_saem_dos_nomes_e_os_emojis_ficam(string name, string? expected) =>
        Assert.Equal(expected, MemberNames.Normalize(name, 60));
}
