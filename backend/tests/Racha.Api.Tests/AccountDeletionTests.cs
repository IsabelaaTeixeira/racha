using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>Excluir a conta e exportar os dados (passo 2 da publicação, decisões de 22/12/2026).</summary>
public sealed class AccountDeletionTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AlineAndBruno = ["Aline", "Bruno"];

    private const string Today = "2026-11-19";

    // Um CPF válido (os dígitos verificadores batem)
    private const string Cpf = "52998224725";

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private static readonly Uri Deletion = Url("/api/me/deletion");
    private static readonly Uri Export = Url("/api/me/export");

    /// <summary>
    /// O Bar do Zé da Lia (admin) com a Aline e o Bruno, só com o nome, e a Bia, que entrou pelo
    /// convite. O Caio tem conta, fora do racha.
    /// </summary>
    private sealed class TestRacha : IAsyncDisposable
    {
        public required RachaApp App { get; init; }
        public required HttpClient Lia { get; init; }
        public required HttpClient Bia { get; init; }
        public required HttpClient Caio { get; init; }
        public required Dictionary<string, Guid> Users { get; init; }
        public required GroupResponse Group { get; init; }
        public required string Invite { get; init; }
        public required string Prefix { get; init; }

        public Guid IdOf(string name) => Group.Members.Single(m => m.Name == name).Id;

        public Uri Path(string rest = "") => Url($"/api/groups/{Group.Id}{rest}");

        public async ValueTask DisposeAsync()
        {
            Lia.Dispose();
            Bia.Dispose();
            Caio.Dispose();
            await App.DisposeAsync();
        }
    }

    private async Task<TestRacha> RachaAsync(string prefix)
    {
        var app = new RachaApp(database);
        var (lia, bia, caio) = (app.CreateApiClient(), app.CreateApiClient(), app.CreateApiClient());
        var users = new Dictionary<string, Guid>();
        foreach (var (client, name) in new[] { (lia, "Lia"), (bia, "Bia"), (caio, "Caio") })
        {
            users[name] = (await app.LoginAsync(client, EmailOf(prefix, name))).User.Id;
            await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        }
        var group = await CreateGroupAsync(lia, "Bar do Zé", AlineAndBruno);
        var invite = await InviteOfAsync(lia, group.Id);
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await bia.PostAsJsonAsync(Url($"/api/invites/{invite}/join"), new { name = "Bia" }, Cancellation);
        var full = (await lia.GetFromJsonAsync<GroupResponse>(Url($"/api/groups/{group.Id}"), Cancellation))!;
        return new TestRacha { App = app, Lia = lia, Bia = bia, Caio = caio, Users = users, Group = full, Invite = invite, Prefix = prefix };
    }

    private static string EmailOf(string prefix, string name) => $"{prefix}-{name.ToLowerInvariant()}@exemplo.com";

    private static async Task<GroupResponse> CreateGroupAsync(HttpClient client, string name, string[] people)
    {
        var created = await client.PostAsJsonAsync(Url("/api/groups"), new { name, kind = "quick", people }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
    }

    private static async Task<string> InviteOfAsync(HttpClient client, Guid groupId) =>
        (await client.GetFromJsonAsync<InviteResponse>(Url($"/api/groups/{groupId}/invite"), Cancellation))!.Url.Split("/c/")[1];

    /// <summary>Uma conta por igual entre as pessoas, paga por uma delas.</summary>
    private static async Task ExpenseAsync(HttpClient client, Guid groupId, long subtotal, Guid payer, Guid[] people)
    {
        var response = await client.PostAsJsonAsync(Url($"/api/groups/{groupId}/expenses"), new
        {
            description = "Pizza",
            date = Today,
            subtotal,
            serviceFeeBasisPoints = 0,
            split = new { method = "equal", participants = people },
            payment = new { method = "single", payer },
        }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<DeletionPreview> PreviewAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<DeletionPreview>(Deletion, Cancellation))!;

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client) => client.DeleteAsync(Routes.Me, Cancellation);

    private static async Task<List<HistoryEntryResponse>> HistoryAsync(HttpClient client, Guid groupId) =>
        (await client.GetFromJsonAsync<List<HistoryEntryResponse>>(Url($"/api/groups/{groupId}/history"), Cancellation))!;

    private async Task<bool> GroupExistsAsync(Guid groupId)
    {
        await using var db = database.CreateContext();
        return await db.Groups.AnyAsync(g => g.Id == groupId, Cancellation);
    }

    [Fact]
    public async Task Excluir_pede_um_login_recente()
    {
        await using var racha = await RachaAsync("excluir-login");
        racha.App.Time.Advance(SessionService.RecentLogin + TimeSpan.FromMinutes(1));

        var preview = await PreviewAsync(racha.Bia);
        var old = await DeleteAsync(racha.Bia);

        Assert.False(preview.RecentLogin);
        Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
        var reauth = (await old.Content.ReadFromJsonAsync<ReauthResponse>(Cancellation))!;
        Assert.Equal(new ReauthResponse("Por segurança, entre de novo antes de excluir a conta.", Reauth: true), reauth);
        Assert.Equal(HttpStatusCode.OK, (await racha.Bia.GetAsync(Routes.Me, Cancellation)).StatusCode);
        Assert.Empty(racha.App.Notices.Sent);

        // Entrando de novo, vale
        await racha.App.LoginAsync(racha.Bia, EmailOf(racha.Prefix, "Bia"));
        Assert.True((await PreviewAsync(racha.Bia)).RecentLogin);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(racha.Bia)).StatusCode);
    }

    [Fact]
    public async Task Excluir_sem_o_cabecalho_do_site_e_recusado()
    {
        await using var racha = await RachaAsync("excluir-csrf");
        // Com o cookie da Bia, mas sem o cabeçalho que só o site manda (um pedido de outro site)
        racha.Bia.DefaultRequestHeaders.Remove(CsrfProtection.HeaderName);

        var response = await DeleteAsync(racha.Bia);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = database.CreateContext();
        Assert.True(await db.Users.AnyAsync(u => u.Id == racha.Users["Bia"], Cancellation));
    }

    [Fact]
    public async Task Excluir_apaga_a_conta_e_o_nome_fica_no_racha_com_o_saldo()
    {
        await using var racha = await RachaAsync("excluir");
        var (lia, aline, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        await ExpenseAsync(racha.Lia, racha.Group.Id, 12000, lia, [lia, aline, bruno, bia]);
        Assert.Equal(HttpStatusCode.OK, (await racha.Bia.PutAsJsonAsync(Url("/api/me/pix"), new { type = PixKeyTypes.Cpf, value = Cpf }, Cancellation)).StatusCode);
        // Um pedido de link ainda válido, com o e-mail dela
        await racha.Bia.PostAsJsonAsync(Routes.Link, new { email = EmailOf(racha.Prefix, "Bia") }, Cancellation);

        var response = await DeleteAsync(racha.Bia);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        // O cookie sai, e a sessão também (no banco)
        Assert.Equal(HttpStatusCode.Unauthorized, (await racha.Bia.GetAsync(Routes.Me, Cancellation)).StatusCode);
        await using (var db = database.CreateContext())
        {
            var userId = racha.Users["Bia"];
            Assert.False(await db.Users.AnyAsync(u => u.Id == userId, Cancellation));
            Assert.False(await db.Sessions.AnyAsync(s => s.UserId == userId, Cancellation));
            Assert.False(await db.LoginLinks.AnyAsync(l => l.Email == EmailOf(racha.Prefix, "Bia"), Cancellation));
            var deleted = await db.DeletedAccounts.SingleAsync(d => d.UserId == userId, Cancellation);
            Assert.Equal(racha.App.Time.GetUtcNow(), deleted.DeletedAt);
            var member = await db.Members.SingleAsync(m => m.Id == bia, Cancellation);
            Assert.Equal("Bia", member.Name);
            Assert.Null(member.UserId);
        }
        // O nome continua devendo à Lia, sem conta
        var group = (await racha.Lia.GetFromJsonAsync<GroupResponse>(racha.Path(), Cancellation))!;
        Assert.False(group.Members.Single(m => m.Id == bia).HasAccount);
        var settlement = (await racha.Lia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;
        Assert.Contains(settlement.Debts, d => d.From == bia && d.To == lia && d.Amount == 3000);
        // No histórico, como quem sai do racha
        var left = (await HistoryAsync(racha.Lia, racha.Group.Id))[0];
        Assert.Equal(GroupEventTypes.MemberLeft, left.Type);
        Assert.Equal("Bia", left.Data.GetProperty("name").GetString());
        // O aviso por e-mail, depois do da chave Pix
        var notice = racha.App.Notices.Sent.Last();
        Assert.Equal(EmailOf(racha.Prefix, "Bia"), notice.Recipient);
        Assert.Equal("Sua conta no Racha foi excluída", notice.Subject);
    }

    [Fact]
    public async Task A_previa_mostra_as_dividas_e_o_que_acontece_com_cada_racha()
    {
        await using var racha = await RachaAsync("previa");
        var (lia, aline, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        await ExpenseAsync(racha.Lia, racha.Group.Id, 12000, lia, [lia, aline, bruno, bia]);
        // Um racha só da Lia, sem contas, e outro só dela, com dívida
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));
        await CreateGroupAsync(racha.Lia, "Churrasco", AlineAndBruno);
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));
        var owing = await CreateGroupAsync(racha.Lia, "Cinema", AlineAndBruno);
        var owingAline = owing.Members.Single(m => m.Name == "Aline").Id;
        await ExpenseAsync(racha.Lia, owing.Id, 2000, owingAline, [owing.You, owingAline]);

        var byLia = await PreviewAsync(racha.Lia);
        var byBia = await PreviewAsync(racha.Bia);

        Assert.True(byLia.RecentLogin);
        Assert.False(byLia.HasPixKey);
        // Do mais novo para o mais antigo
        Assert.Equal(["Cinema", "Churrasco", "Bar do Zé"], byLia.Groups.Select(g => g.Name));
        var cinema = byLia.Groups[0];
        Assert.Equal(GroupFates.Unattended, cinema.Fate);
        Assert.Equal([new DebtLine("Aline", 1000)], cinema.YouOwe);
        Assert.Equal(GroupFates.Deleted, byLia.Groups[1].Fate);
        Assert.Empty(byLia.Groups[1].YouOwe);
        var bar = byLia.Groups[2];
        Assert.Equal(GroupFates.Stays, bar.Fate);
        Assert.Equal("Bia", bar.NewAdmin);
        Assert.Empty(bar.YouOwe);
        Assert.Equal([new DebtLine("Aline", 3000), new DebtLine("Bia", 3000), new DebtLine("Bruno", 3000)], bar.OwedToYou.OrderBy(d => d.Name));
        // A Bia não é admin: ninguém novo vira admin quando ela sai
        var biaBar = Assert.Single(byBia.Groups);
        Assert.Null(biaBar.NewAdmin);
        Assert.Equal(GroupFates.Stays, biaBar.Fate);
        Assert.Equal([new DebtLine("Lia", 3000)], biaBar.YouOwe);
        Assert.Equal(HttpStatusCode.Unauthorized, (await racha.App.CreateApiClient().GetAsync(Deletion, Cancellation)).StatusCode);
    }

    [Fact]
    public async Task A_ultima_admin_passa_a_funcao_e_os_rachas_so_dela_somem_sem_divida()
    {
        await using var racha = await RachaAsync("ultima-admin");
        var lia = racha.IdOf("Lia");
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));
        var empty = await CreateGroupAsync(racha.Lia, "Churrasco", AlineAndBruno);
        var owing = await CreateGroupAsync(racha.Lia, "Cinema", AlineAndBruno);
        var owingAline = owing.Members.Single(m => m.Name == "Aline").Id;
        await ExpenseAsync(racha.Lia, owing.Id, 2000, owingAline, [owing.You, owingAline]);
        var tab = await CreateGroupAsync(racha.Lia, "Boteco", AlineAndBruno);
        var tabAline = tab.Members.Single(m => m.Name == "Aline").Id;
        var order = await racha.Lia.PostAsJsonAsync(
            Url($"/api/groups/{tab.Id}/tab/orders"), new { description = "Chope", amount = 1200, consumers = new[] { tabAline } }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, order.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(racha.Lia)).StatusCode);

        // No Bar do Zé, a Bia (a única com conta que ficou) vira admin
        var bar = (await racha.Bia.GetFromJsonAsync<GroupResponse>(racha.Path(), Cancellation))!;
        Assert.True(bar.Members.Single(m => m.Name == "Bia").IsAdmin);
        Assert.False(bar.Members.Single(m => m.Id == lia).IsAdmin);
        var history = await HistoryAsync(racha.Bia, racha.Group.Id);
        Assert.Equal([GroupEventTypes.AdminGranted, GroupEventTypes.MemberLeft], history.Take(2).Select(h => h.Type));
        Assert.True(history[0].Data.GetProperty("automatic").GetBoolean());
        // O racha sem ninguém com conta e sem dívida some; com dívida ou comanda aberta, fica
        Assert.False(await GroupExistsAsync(empty.Id));
        Assert.True(await GroupExistsAsync(owing.Id));
        Assert.True(await GroupExistsAsync(tab.Id));
        Assert.True(await GroupExistsAsync(racha.Group.Id));
        await using var db = database.CreateContext();
        Assert.False(await db.Members.AnyAsync(m => m.GroupId == owing.Id && (m.UserId != null || m.IsAdmin), Cancellation));
    }

    [Fact]
    public async Task Quem_volta_entra_de_novo_e_assume_o_nome_pelo_convite()
    {
        await using var racha = await RachaAsync("voltar");
        var (lia, aline, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        await ExpenseAsync(racha.Lia, racha.Group.Id, 12000, lia, [lia, aline, bruno, bia]);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(racha.Bia)).StatusCode);

        var login = await racha.App.LoginAsync(racha.Bia, EmailOf(racha.Prefix, "Bia"));
        var join = await racha.Bia.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = bia }, Cancellation);

        Assert.True(login.Created);
        Assert.NotEqual(racha.Users["Bia"], login.User.Id);
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var settlement = (await racha.Bia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;
        Assert.Contains(settlement.Debts, d => d.From == bia && d.To == lia && d.Amount == 3000);
    }

    [Fact]
    public async Task A_chave_informada_por_um_admin_sai_junto()
    {
        await using var racha = await RachaAsync("chave-informada");
        var aline = racha.IdOf("Aline");
        var informed = await racha.Lia.PutAsJsonAsync(
            racha.Path($"/members/{aline}/pix"), new { type = PixKeyTypes.Phone, value = "(11) 98765-4321", authorized = true }, Cancellation);
        Assert.Equal(HttpStatusCode.OK, informed.StatusCode);
        // A Aline cria a conta e assume o nome, sem cadastrar a própria chave
        using var alineClient = racha.App.CreateApiClient();
        await racha.App.LoginAsync(alineClient, EmailOf(racha.Prefix, "Aline"));
        await alineClient.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = aline }, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(alineClient)).StatusCode);

        await using var db = database.CreateContext();
        var member = await db.Members.SingleAsync(m => m.Id == aline, Cancellation);
        Assert.Null(member.PixKey);
        Assert.Null(member.PixType);
        Assert.Null(member.PixInformedByMemberId);
    }

    [Fact]
    public async Task A_exclusao_e_refeita_quando_a_conta_volta_com_uma_copia_de_seguranca()
    {
        await using var racha = await RachaAsync("copia");
        var bia = racha.IdOf("Bia");
        var userId = racha.Users["Bia"];
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(racha.Bia)).StatusCode);
        var notices = racha.App.Notices.Sent.Count;
        // A cópia de antes da exclusão é restaurada: a conta e o vínculo com o nome voltam
        await using (var db = database.CreateContext())
        {
            db.Users.Add(new User { Id = userId, Email = EmailOf(racha.Prefix, "Bia"), Name = "Bia", CreatedAt = racha.App.Time.GetUtcNow() });
            await db.SaveChangesAsync(Cancellation);
            await db.Members.Where(m => m.Id == bia).ExecuteUpdateAsync(set => set.SetProperty(m => m.UserId, userId), Cancellation);
        }

        var cleanup = racha.App.Services.GetRequiredService<ExpiredRecordsCleanup>();
        await cleanup.RunOnceAsync(Cancellation);

        await using (var db = database.CreateContext())
        {
            Assert.False(await db.Users.AnyAsync(u => u.Id == userId, Cancellation));
            Assert.Null((await db.Members.SingleAsync(m => m.Id == bia, Cancellation)).UserId);
            Assert.True(await db.DeletedAccounts.AnyAsync(d => d.UserId == userId, Cancellation));
        }
        // Sem um segundo e-mail
        Assert.Equal(notices, racha.App.Notices.Sent.Count);

        // Depois do prazo das cópias, o identificador também sai
        racha.App.Time.Advance(TimeSpan.FromDays(30));
        await cleanup.RunOnceAsync(Cancellation);
        await using (var db = database.CreateContext())
        {
            Assert.False(await db.DeletedAccounts.AnyAsync(d => d.UserId == userId, Cancellation));
        }
    }

    [Fact]
    public async Task Exportar_baixa_um_json_com_o_que_a_pessoa_ve_no_app()
    {
        await using var racha = await RachaAsync("exportar");
        var (lia, aline, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        await ExpenseAsync(racha.Lia, racha.Group.Id, 12000, lia, [lia, aline, bruno, bia]);
        Assert.Equal(HttpStatusCode.Created, (await racha.Lia.PostAsJsonAsync(racha.Path("/payments"), new { from = bia, to = lia, amount = 3000 }, Cancellation)).StatusCode);
        await racha.Lia.PostAsJsonAsync(racha.Path("/tab/orders"), new { description = "Chope", amount = 1200, consumers = new[] { aline } }, Cancellation);
        await racha.Lia.PutAsJsonAsync(Url("/api/me/pix"), new { type = PixKeyTypes.Cpf, value = Cpf }, Cancellation);

        var response = await racha.Lia.GetAsync(Export, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("racha-dados-2026-11-19.json", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        // Acentos legíveis, chave mascarada, nenhum hash ou token
        Assert.Contains("\"Bar do Zé\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Cpf, text, StringComparison.Ordinal);
        Assert.DoesNotContain("hash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);

        var export = JsonSerializer.Deserialize<AccountExport>(text, AccountExportService.Json)!;
        Assert.Equal(AccountExportService.FormatVersion, export.Version);
        Assert.Equal(EmailOf(racha.Prefix, "Lia"), export.Account.Email);
        Assert.Equal("Lia", export.Account.Name);
        Assert.False(export.Account.GoogleLinked);
        Assert.Equal(PixKeyTypes.Cpf, export.Account.PixKey?.Type);
        Assert.Equal("CPF · •••.982.247-••", export.Account.PixKey?.Masked);
        Assert.True(Assert.Single(export.Sessions).ThisDevice);
        var group = Assert.Single(export.Groups);
        Assert.Equal("Bar do Zé", group.Name);
        Assert.Equal("quick", group.Kind);
        Assert.Equal(lia, group.You);
        Assert.Equal(["Aline", "Bia", "Bruno", "Lia"], group.Members.Select(m => m.Name));
        var expense = Assert.Single(group.Expenses);
        Assert.Equal(12000, expense.Total);
        Assert.Equal(4, expense.Shares.Count);
        var payment = Assert.Single(group.Payments);
        Assert.Equal((bia, lia, 3000L), (payment.From, payment.To, payment.Amount));
        Assert.Equal("Chope", Assert.Single(group.OpenTab).Description);
        Assert.Equal(6000, group.Debts.Sum(d => d.Amount));
        Assert.Equal(GroupEventTypes.Created, group.History[0].Type);

        // Quem não está no racha não leva nada dele
        var byCaio = JsonSerializer.Deserialize<AccountExport>(await racha.Caio.GetStringAsync(Export, Cancellation), AccountExportService.Json)!;
        Assert.Empty(byCaio.Groups);
        Assert.Equal(HttpStatusCode.Unauthorized, (await racha.App.CreateApiClient().GetAsync(Export, Cancellation)).StatusCode);
    }
}
