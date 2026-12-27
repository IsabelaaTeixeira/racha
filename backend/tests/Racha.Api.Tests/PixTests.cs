using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Groups;
using Racha.Api.Pix;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>As chaves Pix: a própria, a de quem não tem conta, e o copia e cola nas dívidas.</summary>
public sealed class PixTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AlineAndBruno = ["Aline", "Bruno"];

    private const string Today = "2026-11-19";

    // Um CPF válido (os dígitos verificadores batem)
    private const string Cpf = "52998224725";

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private static readonly Uri MyPix = Url("/api/me/pix");

    /// <summary>A Lia (admin) com a Aline e o Bruno, só com o nome, e a Bia pelo convite. O Caio tem conta, fora do racha.</summary>
    private sealed class TestRacha : IAsyncDisposable
    {
        public required RachaApp App { get; init; }
        public required HttpClient Lia { get; init; }
        public required HttpClient Bia { get; init; }
        public required HttpClient Caio { get; init; }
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
        foreach (var (client, name) in new[] { (lia, "Lia"), (bia, "Bia"), (caio, "Caio") })
        {
            await app.LoginAsync(client, $"{prefix}-{name.ToLowerInvariant()}@exemplo.com");
            await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        }
        var created = await lia.PostAsJsonAsync(Url("/api/groups"), new { name = "Bar do Zé", kind = "quick", people = AlineAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var invite = (await lia.GetFromJsonAsync<InviteResponse>(Url($"/api/groups/{group.Id}/invite"), Cancellation))!.Url.Split("/c/")[1];
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await bia.PostAsJsonAsync(Url($"/api/invites/{invite}/join"), new { name = "Bia" }, Cancellation);
        var full = (await lia.GetFromJsonAsync<GroupResponse>(Url($"/api/groups/{group.Id}"), Cancellation))!;
        return new TestRacha { App = app, Lia = lia, Bia = bia, Caio = caio, Group = full, Invite = invite, Prefix = prefix };
    }

    private static Task<HttpResponseMessage> SetOwnAsync(HttpClient client, string type, string value) =>
        client.PutAsJsonAsync(MyPix, new { type, value }, Cancellation);

    private static Task<HttpResponseMessage> InformAsync(TestRacha racha, HttpClient client, Guid memberId, string type, string value, bool authorized = true) =>
        client.PutAsJsonAsync(racha.Path($"/members/{memberId}/pix"), new { type, value, authorized }, Cancellation);

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task A_propria_chave_fica_criptografada_aparece_mascarada_e_avisa_por_email()
    {
        await using var racha = await RachaAsync("propria");

        var response = await SetOwnAsync(racha.Lia, PixKeyTypes.Cpf, "529.982.247-25");
        var mine = (await racha.Lia.GetFromJsonAsync<PixKeyResponse>(MyPix, Cancellation))!;
        var none = await racha.Bia.GetAsync(MyPix, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new PixKeyResponse(PixKeyTypes.Cpf, "CPF · •••.982.247-••", null), mine);
        Assert.Equal(HttpStatusCode.NoContent, none.StatusCode);
        var notice = Assert.Single(racha.App.Notices.Sent);
        Assert.Equal(("propria-lia@exemplo.com", "Sua chave Pix mudou"), (notice.Recipient, notice.Subject));
        Assert.Contains("CPF · •••.982.247-••", notice.Body);
        Assert.DoesNotContain(Cpf, notice.Body);
        // No banco, a chave nunca fica aberta
        await using var db = database.CreateContext();
        var stored = await db.Users.Where(u => u.Email == "propria-lia@exemplo.com").Select(u => u.PixKey).SingleAsync(Cancellation);
        Assert.DoesNotContain(Cpf, stored);
    }

    [Fact]
    public async Task Trocar_a_chave_pede_um_login_recente()
    {
        await using var racha = await RachaAsync("recente");
        racha.App.Time.Advance(SessionService.RecentLogin + TimeSpan.FromMinutes(1));

        var old = await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");
        await racha.App.LoginAsync(racha.Lia, "recente-lia@exemplo.com");
        var fresh = await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");

        Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
        var reauth = (await old.Content.ReadFromJsonAsync<ReauthResponse>(Cancellation))!;
        Assert.Equal(new ReauthResponse("Por segurança, entre de novo antes de trocar a chave Pix.", Reauth: true), reauth);
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
    }

    [Theory]
    [InlineData(PixKeyTypes.Cpf, "111.111.111-11", "Esse CPF não é válido. Confira os números.")]
    [InlineData(PixKeyTypes.Phone, "(20) 98765-4321", "Esse celular não é válido. Use o DDD e o número, como (11) 98765-4321.")]
    [InlineData("cnpj", "11.222.333/0001-81", "Escolha o tipo da chave Pix.")]
    public async Task Uma_chave_invalida_e_recusada_com_o_motivo(string type, string value, string message)
    {
        await using var racha = await RachaAsync($"invalida{type}");
        var response = await SetOwnAsync(racha.Lia, type, value);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(message, await ErrorOf(response));
        Assert.Empty(racha.App.Notices.Sent);
    }

    [Fact]
    public async Task So_quem_administra_informa_a_chave_de_quem_nao_tem_conta_com_autorizacao()
    {
        await using var racha = await RachaAsync("informar");
        var (aline, bia) = (racha.IdOf("Aline"), racha.IdOf("Bia"));

        var byBia = await InformAsync(racha, racha.Bia, aline, PixKeyTypes.Phone, "(11) 98765-4321");
        var unauthorized = await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Phone, "(11) 98765-4321", authorized: false);
        var withAccount = await InformAsync(racha, racha.Lia, bia, PixKeyTypes.Phone, "(11) 98765-4321");
        var done = await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Phone, "(11) 98765-4321");
        var seen = (await racha.Lia.GetFromJsonAsync<PixKeyResponse>(racha.Path($"/members/{aline}/pix"), Cancellation))!;
        var seenByBia = await racha.Bia.GetAsync(racha.Path($"/members/{aline}/pix"), Cancellation);
        var outsider = await InformAsync(racha, racha.Caio, aline, PixKeyTypes.Phone, "(11) 98765-4321");

        Assert.Equal(HttpStatusCode.Forbidden, byBia.StatusCode);
        Assert.Equal("Só quem administra o racha informa a chave Pix de quem não tem conta.", await ErrorOf(byBia));
        Assert.Equal("Confirme que a pessoa te passou esta chave para receber.", await ErrorOf(unauthorized));
        Assert.Equal(HttpStatusCode.Conflict, withAccount.StatusCode);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Equal(new PixKeyResponse(PixKeyTypes.Phone, "Celular · (11) •••••-4321", racha.IdOf("Lia")), seen);
        Assert.Equal(HttpStatusCode.Forbidden, seenByBia.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
        // O histórico diz quem informou, sem a chave
        var history = (await racha.Lia.GetFromJsonAsync<List<HistoryEntryResponse>>(racha.Path("/history"), Cancellation))!;
        var line = Assert.Single(history, e => e.Type == GroupEventTypes.PixInformed);
        Assert.Equal("Aline", line.Data.GetProperty("name").GetString());
        Assert.DoesNotContain("98765", line.Data.ToString());

        Assert.Equal(HttpStatusCode.NoContent, (await racha.Lia.DeleteAsync(racha.Path($"/members/{aline}/pix"), Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await racha.Lia.GetAsync(racha.Path($"/members/{aline}/pix"), Cancellation)).StatusCode);
    }

    [Fact]
    public async Task O_copia_e_cola_so_vai_para_quem_deve_ou_recebe()
    {
        await using var racha = await RachaAsync("copiaecola");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        await SetOwnAsync(racha.Lia, PixKeyTypes.Cpf, Cpf);
        var expense = await racha.Lia.PostAsJsonAsync(racha.Path("/expenses"), new
        {
            description = "Pizza",
            date = Today,
            subtotal = 9000,
            serviceFeeBasisPoints = 0,
            split = new { method = "equal", participants = new[] { lia, aline, bia } },
            payment = new { method = "single", payer = lia },
        }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, expense.StatusCode);

        var byBia = (await racha.Bia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;
        var byLia = (await racha.Lia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;

        var biaDebt = byBia.Debts.Single(d => d.From == bia);
        var alineDebtForBia = byBia.Debts.Single(d => d.From == aline);
        Assert.NotNull(biaDebt.Pix);
        Assert.Equal("CPF · •••.982.247-••", biaDebt.Pix!.Masked);
        Assert.Contains(Cpf, biaDebt.Pix.Payload);
        Assert.Contains("540530.00", biaDebt.Pix.Payload);
        Assert.Contains("5903LIA", biaDebt.Pix.Payload);
        // A dívida da Aline não é da Bia: ela só sabe que a Lia tem chave
        Assert.Null(alineDebtForBia.Pix);
        Assert.True(alineDebtForBia.ReceiverHasPix);
        // Quem recebe vê o próprio Pix em cada dívida (o "Mostrar meu Pix")
        Assert.All(byLia.Debts, d => Assert.NotNull(d.Pix));
    }

    /// <summary>Uma conta paga por quem recebe e dividida com a Bia, que passa a dever a essa pessoa.</summary>
    private static async Task BiaOwesAsync(TestRacha racha, string receiver)
    {
        var to = racha.IdOf(receiver);
        var expense = await racha.Lia.PostAsJsonAsync(racha.Path("/expenses"), new
        {
            description = "Pizza",
            date = Today,
            subtotal = 6000,
            serviceFeeBasisPoints = 0,
            split = new { method = "equal", participants = new[] { to, racha.IdOf("Bia") } },
            payment = new { method = "single", payer = to },
        }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, expense.StatusCode);
    }

    /// <summary>O aviso de chave trocada que a Bia, que deve, recebe junto com o Pix.</summary>
    private static async Task<DateTimeOffset?> NoticeForBiaAsync(TestRacha racha)
    {
        var settlement = (await racha.Bia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;
        return Assert.Single(settlement.Debts).Pix!.ChangedAt;
    }

    [Fact]
    public async Task Trocar_a_chave_avisa_quem_vai_pagar_por_7_dias()
    {
        await using var racha = await RachaAsync("aviso");
        await BiaOwesAsync(racha, "Lia");
        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");
        var first = await NoticeForBiaAsync(racha);
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));

        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "outra@exemplo.com");
        var changedAt = racha.App.Time.Now;
        var changed = await NoticeForBiaAsync(racha);
        racha.App.Time.Advance(PixService.ChangeNotice - TimeSpan.FromSeconds(1));
        var lastMoment = await NoticeForBiaAsync(racha);
        racha.App.Time.Advance(TimeSpan.FromSeconds(1));
        var after = await NoticeForBiaAsync(racha);

        // A primeira chave não é troca: sem isso, quase todo racha novo teria um aviso
        Assert.Null(first);
        Assert.Equal(changedAt, changed);
        Assert.Equal(changedAt, lastMoment);
        Assert.Null(after);
    }

    [Fact]
    public async Task Salvar_a_mesma_chave_nao_conta_como_troca()
    {
        await using var racha = await RachaAsync("mesmachave");
        await BiaOwesAsync(racha, "Lia");
        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");

        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "Lia@Exemplo.com");

        Assert.Null(await NoticeForBiaAsync(racha));
    }

    // Sem isso, apagar a chave antes de cadastrar a outra seria um jeito de fugir do aviso
    [Fact]
    public async Task Apagar_a_chave_e_cadastrar_outra_conta_como_troca()
    {
        await using var racha = await RachaAsync("apagaretrocar");
        await BiaOwesAsync(racha, "Lia");
        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");
        await racha.Lia.DeleteAsync(MyPix, Cancellation);
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));

        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "outra@exemplo.com");

        Assert.Equal(racha.App.Time.Now, await NoticeForBiaAsync(racha));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Trocar_a_chave_informada_tambem_avisa(bool removeFirst)
    {
        await using var racha = await RachaAsync($"informada{removeFirst}");
        var aline = racha.IdOf("Aline");
        await BiaOwesAsync(racha, "Aline");
        await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Email, "aline@exemplo.com");
        var first = await NoticeForBiaAsync(racha);
        if (removeFirst)
        {
            await racha.Lia.DeleteAsync(racha.Path($"/members/{aline}/pix"), Cancellation);
        }
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));

        await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Email, "outra@exemplo.com");

        Assert.Null(first);
        Assert.Equal(racha.App.Time.Now, await NoticeForBiaAsync(racha));
    }

    // Quem assume um nome pelo convite pode não ser a pessoa: para quem deve, a chave trocou
    [Fact]
    public async Task Cadastrar_a_propria_chave_no_lugar_da_informada_tambem_avisa()
    {
        await using var racha = await RachaAsync("assumirtroca");
        var aline = racha.IdOf("Aline");
        await BiaOwesAsync(racha, "Aline");
        await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Email, "aline@exemplo.com");
        await racha.Caio.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = aline }, Cancellation);

        await SetOwnAsync(racha.Caio, PixKeyTypes.Email, "caio@exemplo.com");

        Assert.Equal(racha.App.Time.Now, await NoticeForBiaAsync(racha));
    }

    [Fact]
    public async Task Cadastrar_a_mesma_chave_que_estava_informada_nao_e_troca()
    {
        await using var racha = await RachaAsync("assumirigual");
        var aline = racha.IdOf("Aline");
        await BiaOwesAsync(racha, "Aline");
        await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Email, "aline@exemplo.com");
        await racha.Caio.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = aline }, Cancellation);

        await SetOwnAsync(racha.Caio, PixKeyTypes.Email, "aline@exemplo.com");

        Assert.Null(await NoticeForBiaAsync(racha));
    }

    [Fact]
    public async Task Quem_ja_tem_chave_e_assume_um_nome_com_chave_informada_tambem_avisa()
    {
        await using var racha = await RachaAsync("assumircomchave");
        var aline = racha.IdOf("Aline");
        await BiaOwesAsync(racha, "Aline");
        await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Email, "aline@exemplo.com");
        await SetOwnAsync(racha.Caio, PixKeyTypes.Email, "caio@exemplo.com");
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));

        await racha.Caio.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = aline }, Cancellation);

        Assert.Equal(racha.App.Time.Now, await NoticeForBiaAsync(racha));
    }

    // Um admin não consegue tirar alguém do racha e informar outra chave no lugar sem o aviso
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Informar_uma_chave_depois_que_a_pessoa_saiu_tambem_avisa(bool leftAlone)
    {
        await using var racha = await RachaAsync($"saiu{leftAlone}");
        var aline = racha.IdOf("Aline");
        await BiaOwesAsync(racha, "Aline");
        await SetOwnAsync(racha.Caio, PixKeyTypes.Email, "caio@exemplo.com");
        await racha.Caio.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = aline }, Cancellation);
        var first = await NoticeForBiaAsync(racha);
        var exit = leftAlone
            ? await racha.Caio.PostAsync(racha.Path("/leave"), content: null, Cancellation)
            : await racha.Lia.DeleteAsync(racha.Path($"/members/{aline}"), Cancellation);
        racha.App.Time.Advance(TimeSpan.FromMinutes(1));

        await InformAsync(racha, racha.Lia, aline, PixKeyTypes.Email, "outra@exemplo.com");

        Assert.Null(first);
        Assert.Equal(HttpStatusCode.NoContent, exit.StatusCode);
        Assert.Equal(racha.App.Time.Now, await NoticeForBiaAsync(racha));
    }

    // Se a chave de criptografia se perder, as pessoas cadastram de novo (docs/adr/0009)
    [Fact]
    public async Task Uma_chave_que_nao_abre_mais_pode_ser_trocada()
    {
        await using var racha = await RachaAsync("ilegivel");
        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");
        await using (var db = database.CreateContext())
        {
            await db.Users.Where(u => u.Email == "ilegivel-lia@exemplo.com")
                .ExecuteUpdateAsync(set => set.SetProperty(u => u.PixKey, Convert.ToBase64String(new byte[40])), Cancellation);
        }

        var response = await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "outra@exemplo.com");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Quando_a_pessoa_entra_e_cadastra_a_propria_chave_a_informada_some()
    {
        await using var racha = await RachaAsync("assumir");
        var bruno = racha.IdOf("Bruno");
        await InformAsync(racha, racha.Lia, bruno, PixKeyTypes.Email, "bruno@exemplo.com");
        // O Caio entra pelo convite e assume o nome Bruno
        var joined = await racha.Caio.PostAsJsonAsync(Url($"/api/invites/{racha.Invite}/join"), new { memberId = bruno }, Cancellation);
        Assert.True(joined.IsSuccessStatusCode);

        await SetOwnAsync(racha.Caio, PixKeyTypes.Email, "caio@exemplo.com");

        await using var db = database.CreateContext();
        var member = await db.Members.SingleAsync(m => m.Id == bruno, Cancellation);
        Assert.Null(member.PixKey);
        Assert.Null(member.PixInformedByMemberId);
    }

    [Fact]
    public async Task Apagar_a_propria_chave_nao_pede_login_recente()
    {
        await using var racha = await RachaAsync("apagar");
        await SetOwnAsync(racha.Lia, PixKeyTypes.Email, "lia@exemplo.com");
        racha.App.Time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(HttpStatusCode.NoContent, (await racha.Lia.DeleteAsync(MyPix, Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await racha.Lia.GetAsync(MyPix, Cancellation)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("curta-demais")]
    public void Fora_do_desenvolvimento_a_api_nao_sobe_sem_a_chave_das_chaves_pix(string? key)
    {
        using var app = new RachaApp(database, environment: "Production", settings: new Dictionary<string, string?> { ["Pix:EncryptionKey"] = key });

        Assert.Contains("Pix__EncryptionKey", app.StartupError(), StringComparison.Ordinal);
    }
}
