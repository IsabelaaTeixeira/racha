using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>O link de convite e entrar no racha por ele.</summary>
public sealed class InviteTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AnaAndBruno = ["Ana", "Bruno"];

    private static Uri Group(Guid id, string rest = "") => new($"/api/groups/{id}{rest}", UriKind.Relative);

    private static Uri Invite(string token, string rest = "") => new($"/api/invites/{token}{rest}", UriKind.Relative);

    private static async Task<UserResponse> SignUpAsync(RachaApp app, HttpClient client, string email, string name)
    {
        await app.LoginAsync(client, email);
        var response = await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        return (await response.Content.ReadFromJsonAsync<UserResponse>(Cancellation))!;
    }

    // A Lia cria o Bar do Zé com a Ana e o Bruno, e pega o link de convite
    private static async Task<(GroupResponse Group, string Token)> BarAsync(RachaApp app, HttpClient lia, string email)
    {
        await SignUpAsync(app, lia, email, "Lia");
        var created = await lia.PostAsJsonAsync(new Uri("/api/groups", UriKind.Relative), new { name = "Bar do Zé", kind = "quick", people = AnaAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var invite = (await lia.GetFromJsonAsync<InviteResponse>(Group(group.Id, "/invite"), Cancellation))!;
        return (group, invite.Url.Split("/c/")[1]);
    }

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task Qualquer_pessoa_do_racha_ve_o_mesmo_link_e_o_banco_guarda_so_o_hash()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "link@exemplo.com");

        var again = (await lia.GetFromJsonAsync<InviteResponse>(Group(group.Id, "/invite"), Cancellation))!;

        Assert.Equal($"https://racha.teste/c/{token}", again.Url);
        Assert.Equal(22, token.Length);
        await using var db = database.CreateContext();
        var stored = await db.Groups.SingleAsync(g => g.Id == group.Id, Cancellation);
        Assert.Equal(SHA256.HashData(WebEncoders.Base64UrlDecode(token)), stored.InviteTokenHash);
        Assert.NotEqual(WebEncoders.Base64UrlDecode(token), stored.InviteTokenHash);
        Assert.DoesNotContain(await db.GroupEvents.ToListAsync(Cancellation), e => e.Data.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_previa_abre_sem_login_e_mostra_o_racha_e_os_nomes_sem_conta()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var anonymous = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "previa@exemplo.com");

        var preview = (await anonymous.GetFromJsonAsync<InvitePreviewResponse>(Invite(token), Cancellation))!;
        var forLia = (await lia.GetFromJsonAsync<InvitePreviewResponse>(Invite(token), Cancellation))!;

        Assert.Equal("Bar do Zé", preview.Name);
        Assert.Equal("quick", preview.Kind);
        Assert.Equal(["Ana", "Bruno"], preview.People.Select(p => p.Name));
        // Quem não está no racha não recebe o identificador dele
        Assert.Null(preview.GroupId);
        Assert.Equal(group.Id, forLia.GroupId);
    }

    [Theory]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("curto")]
    [InlineData("isto-nao-e-um-codigo-de-convite-valido")]
    public async Task Um_link_que_nao_vale_responde_404(string token)
    {
        await using var app = new RachaApp(database);
        using var client = app.CreateApiClient();

        var response = await client.GetAsync(Invite(token), Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Esse convite não vale mais", await ErrorOf(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entrar_assumindo_um_nome_da_lista_registra_quem_assumiu()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var bia = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "assume-lia@exemplo.com");
        await SignUpAsync(app, bia, "assume-bia@exemplo.com", "Beatriz");
        var ana = group.Members.Single(m => m.Name == "Ana");

        var response = await bia.PostAsJsonAsync(Invite(token, "/join"), new { memberId = ana.Id }, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(group.Id, (await response.Content.ReadFromJsonAsync<JoinResponse>(Cancellation))!.GroupId);
        var seenByBia = (await bia.GetFromJsonAsync<GroupResponse>(Group(group.Id), Cancellation))!;
        Assert.Equal(ana.Id, seenByBia.You);
        Assert.True(seenByBia.Members.Single(m => m.Id == ana.Id).HasAccount);
        // No racha, continua o nome que o grupo já usava
        Assert.Equal("Ana", seenByBia.Members.Single(m => m.Id == ana.Id).Name);

        var history = (await lia.GetFromJsonAsync<List<HistoryEntryResponse>>(Group(group.Id, "/history"), Cancellation))!;
        var claimed = history.First();
        Assert.Equal(GroupEventTypes.MemberClaimed, claimed.Type);
        Assert.Equal(ana.Id, claimed.ActorId);
        Assert.Equal("Beatriz", claimed.Data.GetProperty("account").GetString());

        var preview = (await lia.GetFromJsonAsync<InvitePreviewResponse>(Invite(token), Cancellation))!;
        Assert.Equal(["Bruno"], preview.People.Select(p => p.Name));
    }

    [Fact]
    public async Task Um_nome_ja_assumido_nao_pode_ser_assumido_de_novo()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var bia = app.CreateApiClient();
        using var carla = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "tomado-lia@exemplo.com");
        await SignUpAsync(app, bia, "tomado-bia@exemplo.com", "Bia");
        await SignUpAsync(app, carla, "tomado-carla@exemplo.com", "Carla");
        var ana = group.Members.Single(m => m.Name == "Ana");
        var lias = group.Members.Single(m => m.Name == "Lia");

        await bia.PostAsJsonAsync(Invite(token, "/join"), new { memberId = ana.Id }, Cancellation);
        var taken = await carla.PostAsJsonAsync(Invite(token, "/join"), new { memberId = ana.Id }, Cancellation);
        var hasAccount = await carla.PostAsJsonAsync(Invite(token, "/join"), new { memberId = lias.Id }, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Contains("já foi escolhido por outra pessoa", await ErrorOf(taken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, hasAccount.StatusCode);
    }

    [Fact]
    public async Task Duas_pessoas_escolhendo_o_mesmo_nome_ao_mesmo_tempo_so_uma_fica_com_ele()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "corrida-lia@exemplo.com");
        var ana = group.Members.Single(m => m.Name == "Ana");
        var clients = Enumerable.Range(0, 4).Select(_ => app.CreateApiClient()).ToList();
        for (var i = 0; i < clients.Count; i++)
        {
            await SignUpAsync(app, clients[i], $"corrida-{i}@exemplo.com", $"Pessoa {i}");
        }

        var responses = await Task.WhenAll(clients.Select(c => c.PostAsJsonAsync(Invite(token, "/join"), new { memberId = ana.Id }, Cancellation)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        clients.ForEach(c => c.Dispose());
    }

    [Fact]
    public async Task Entrar_como_pessoa_nova_cria_o_nome_com_a_conta()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var dani = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "nova-lia@exemplo.com");
        await SignUpAsync(app, dani, "nova-dani@exemplo.com", "Dani");

        var repeated = await dani.PostAsJsonAsync(Invite(token, "/join"), new { name = "ana" }, Cancellation);
        var joined = await dani.PostAsJsonAsync(Invite(token, "/join"), new { name = " Dani " }, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.Contains("Já tem ana no racha", await ErrorOf(repeated), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        var seen = (await dani.GetFromJsonAsync<GroupResponse>(Group(group.Id), Cancellation))!;
        var you = seen.Members.Single(m => m.Id == seen.You);
        Assert.Equal(new MemberResponse(you.Id, "Dani", true, false), you);
        var history = (await lia.GetFromJsonAsync<List<HistoryEntryResponse>>(Group(group.Id, "/history"), Cancellation))!;
        Assert.Equal(GroupEventTypes.MemberJoined, history.First().Type);
    }

    [Fact]
    public async Task Entrar_de_novo_pelo_mesmo_link_nao_duplica_a_pessoa()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        var (group, token) = await BarAsync(app, lia, "de-novo@exemplo.com");
        var ana = group.Members.Single(m => m.Name == "Ana");

        var response = await lia.PostAsJsonAsync(Invite(token, "/join"), new { memberId = ana.Id }, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var seen = (await lia.GetFromJsonAsync<GroupResponse>(Group(group.Id), Cancellation))!;
        Assert.False(seen.Members.Single(m => m.Id == ana.Id).HasAccount);
    }

    [Fact]
    public async Task Entrar_exige_login_e_uma_escolha()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var anonymous = app.CreateApiClient();
        using var eva = app.CreateApiClient();
        var (_, token) = await BarAsync(app, lia, "exige-lia@exemplo.com");
        await SignUpAsync(app, eva, "exige-eva@exemplo.com", "Eva");

        var withoutLogin = await anonymous.PostAsJsonAsync(Invite(token, "/join"), new { name = "Eva" }, Cancellation);
        var withoutChoice = await eva.PostAsJsonAsync(Invite(token, "/join"), new { }, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutLogin.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withoutChoice.StatusCode);
    }

    [Fact]
    public async Task So_admin_gera_link_novo_e_o_antigo_para_de_valer()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var bia = app.CreateApiClient();
        var (group, oldToken) = await BarAsync(app, lia, "renova-lia@exemplo.com");
        await SignUpAsync(app, bia, "renova-bia@exemplo.com", "Bia");
        await bia.PostAsJsonAsync(Invite(oldToken, "/join"), new { name = "Bia" }, Cancellation);

        var byMember = await bia.PostAsync(Group(group.Id, "/invite"), null, Cancellation);
        var byAdmin = await lia.PostAsync(Group(group.Id, "/invite"), null, Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byAdmin.StatusCode);
        var newToken = (await byAdmin.Content.ReadFromJsonAsync<InviteResponse>(Cancellation))!.Url.Split("/c/")[1];
        Assert.NotEqual(oldToken, newToken);
        Assert.Equal(HttpStatusCode.NotFound, (await bia.GetAsync(Invite(oldToken), Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bia.GetAsync(Invite(newToken), Cancellation)).StatusCode);
        var history = (await lia.GetFromJsonAsync<List<HistoryEntryResponse>>(Group(group.Id, "/history"), Cancellation))!;
        Assert.Equal(GroupEventTypes.InviteRenewed, history.First().Type);
    }

    [Fact]
    public async Task O_link_de_outro_racha_ou_de_fora_do_racha_nao_aparece()
    {
        await using var app = new RachaApp(database);
        using var lia = app.CreateApiClient();
        using var stranger = app.CreateApiClient();
        var (group, _) = await BarAsync(app, lia, "fora-lia@exemplo.com");
        await SignUpAsync(app, stranger, "fora-ze@exemplo.com", "Zé");

        var see = await stranger.GetAsync(Group(group.Id, "/invite"), Cancellation);
        var renew = await stranger.PostAsync(Group(group.Id, "/invite"), null, Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, see.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, renew.StatusCode);
    }

    [Fact]
    public async Task Os_links_de_convite_tem_limite_por_ip()
    {
        await using var app = new RachaApp(database, settings: new Dictionary<string, string?> { ["Accounts:InviteRequestsPerIp"] = "2" });
        using var client = app.CreateApiClient();

        var first = await client.GetAsync(Invite("AAAAAAAAAAAAAAAAAAAAAA"), Cancellation);
        var second = await client.GetAsync(Invite("AAAAAAAAAAAAAAAAAAAAAB"), Cancellation);
        var third = await client.GetAsync(Invite("AAAAAAAAAAAAAAAAAAAAAC"), Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public void Em_producao_sem_a_chave_dos_convites_a_api_nao_sobe()
    {
        using var app = new RachaApp(database, environment: "Production", settings: new Dictionary<string, string?> { ["Groups:InviteKey"] = null });

        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());

        Assert.Contains("Groups__InviteKey", TestEnvironment.Messages(error), StringComparison.Ordinal);
    }

    [Fact]
    public void O_mesmo_racha_e_a_mesma_versao_dao_o_mesmo_link_e_a_chave_muda_tudo()
    {
        var links = Links("chave-um-com-mais-de-trinta-e-dois-caracteres");
        var other = Links("chave-dois-com-mais-de-trinta-e-dois-caracteres");
        var id = Guid.NewGuid();

        Assert.Equal(links.Token(id, 1), links.Token(id, 1));
        Assert.NotEqual(links.Token(id, 1), links.Token(id, 2));
        Assert.NotEqual(links.Token(id, 1), other.Token(id, 1));
        Assert.Null(InviteLinks.HashOf("não é código"));
        Assert.Equal(links.Hash(id, 1), InviteLinks.HashOf(links.Token(id, 1)));
    }

    private static InviteLinks Links(string key) => new(
        Microsoft.Extensions.Options.Options.Create(new GroupsOptions { InviteKey = key }),
        Microsoft.Extensions.Options.Options.Create(new AccountsOptions { PublicUrl = new Uri("https://racha.teste") }),
        new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = "Production" });
}
