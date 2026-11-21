using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Security;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>Lançar, ver, editar, apagar e desfazer contas, e o que as contas mudam no racha.</summary>
public sealed class ExpenseTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // O relógio dos testes começa em 19/11/2026, ao meio-dia em UTC
    private const string Today = "2026-11-19";

    private static readonly string[] AnaAndBruno = ["Ana", "Bruno"];

    private static Uri Url(string path) => new(path, UriKind.Relative);

    /// <summary>
    /// Um racha da Lia (admin) com a Ana e o Bruno, só com o nome. Um minuto depois, a Bia entra
    /// pelo convite como pessoa nova. O Caio tem conta, mas não está no racha.
    /// </summary>
    private sealed class TestRacha : IAsyncDisposable
    {
        public required RachaApp App { get; init; }
        public required HttpClient Lia { get; init; }
        public required HttpClient Bia { get; init; }
        public required HttpClient Caio { get; init; }
        public required GroupResponse Group { get; init; }

        public Guid IdOf(string name) => Group.Members.Single(m => m.Name == name).Id;

        public Uri Expenses(string rest = "") => Url($"/api/groups/{Group.Id}/expenses{rest}");

        public Uri Expense(Guid id, string rest = "") => Url($"/api/groups/{Group.Id}/expenses/{id}{rest}");

        public async ValueTask DisposeAsync()
        {
            Lia.Dispose();
            Bia.Dispose();
            Caio.Dispose();
            await App.DisposeAsync();
        }
    }

    private async Task<TestRacha> RachaAsync(string prefix, string kind = "quick")
    {
        var app = new RachaApp(database);
        var (lia, bia, caio) = (app.CreateApiClient(), app.CreateApiClient(), app.CreateApiClient());
        foreach (var (client, name) in new[] { (lia, "Lia"), (bia, "Bia"), (caio, "Caio") })
        {
            await app.LoginAsync(client, $"{prefix}-{name.ToLowerInvariant()}@exemplo.com");
            await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        }
        var created = await lia.PostAsJsonAsync(Url("/api/groups"), new { name = "Bar do Zé", kind, people = AnaAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var invite = (await lia.GetFromJsonAsync<InviteResponse>(Url($"/api/groups/{group.Id}/invite"), Cancellation))!;
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await bia.PostAsJsonAsync(Url($"/api/invites/{invite.Url.Split("/c/")[1]}/join"), new { name = "Bia" }, Cancellation);
        var full = (await lia.GetFromJsonAsync<GroupResponse>(Url($"/api/groups/{group.Id}"), Cancellation))!;
        return new TestRacha { App = app, Lia = lia, Bia = bia, Caio = caio, Group = full };
    }

    /// <summary>Uma conta por igual entre as pessoas, paga por uma delas.</summary>
    private static object Equal(long subtotal, Guid payer, Guid[] people, string description = "Pizza", int fee = 0, string date = Today, int? version = null) => new
    {
        description,
        date,
        subtotal,
        serviceFeeBasisPoints = fee,
        split = new { method = "equal", participants = people },
        payment = new { method = "single", payer },
        version,
    };

    private static async Task<ExpenseResponse> CreateAsync(TestRacha racha, HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync(racha.Expenses(), body, Cancellation);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!;
    }

    private static async Task<List<ExpenseSummaryResponse>> ListAsync(TestRacha racha, HttpClient client) =>
        (await client.GetFromJsonAsync<List<ExpenseSummaryResponse>>(racha.Expenses(), Cancellation))!;

    private static async Task<List<HistoryEntryResponse>> HistoryAsync(TestRacha racha) =>
        (await racha.Lia.GetFromJsonAsync<List<HistoryEntryResponse>>(Url($"/api/groups/{racha.Group.Id}/history"), Cancellation))!;

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    private static Task<HttpResponseMessage> DeleteAsync(TestRacha racha, HttpClient client, ExpenseResponse expense) =>
        client.DeleteAsync(racha.Expense(expense.Id, $"?version={expense.Version}"), Cancellation);

    private static Task<HttpResponseMessage> UndoAsync(TestRacha racha, HttpClient client, Guid expenseId, int version) =>
        client.PostAsJsonAsync(racha.Expense(expenseId, "/undo"), new { version }, Cancellation);

    [Fact]
    public async Task Lancar_guarda_a_parte_de_cada_pessoa_e_entra_no_historico()
    {
        await using var racha = await RachaAsync("lancar");
        var (lia, ana, bruno) = (racha.IdOf("Lia"), racha.IdOf("Ana"), racha.IdOf("Bruno"));

        var expense = await CreateAsync(racha, racha.Lia, Equal(10000, lia, [bruno, ana, lia]));

        // A Lia lançou: o centavo que sobra é dela, e depois vem a lista do racha (Ana, Bruno)
        Assert.Equal([lia, ana, bruno], expense.Shares.Select(s => s.MemberId));
        Assert.Equal([3334L, 3333L, 3333L], expense.Shares.Select(s => s.Total));
        Assert.Equal([1, 0, 0], expense.Shares.Select(s => s.ExtraCents));
        Assert.Equal([10000L, 0L, 0L], expense.Shares.Select(s => s.Paid));
        Assert.Equal(10000, expense.Total);
        Assert.Equal(new DateOnly(2026, 11, 19), expense.Date);
        Assert.Equal(lia, expense.CreatedById);
        Assert.True(expense.CanEdit);
        Assert.NotNull(expense.UndoUntil);

        var list = await ListAsync(racha, racha.Lia);
        var summary = Assert.Single(list);
        Assert.Equal(("Pizza", 10000L, 3334L), (summary.Description, summary.Total, summary.YourTotal));
        Assert.Equal([lia], summary.PaidBy);

        var entry = (await HistoryAsync(racha))[0];
        Assert.Equal(GroupEventTypes.ExpenseAdded, entry.Type);
        Assert.Equal("Pizza", entry.Data.GetProperty("description").GetString());
        Assert.Equal(10000, entry.Data.GetProperty("total").GetInt64());
        Assert.Equal("Lia", entry.Data.GetProperty("payers")[0].GetString());
    }

    [Fact]
    public async Task A_conta_aberta_traz_o_que_foi_digitado_para_editar_ja_preenchido()
    {
        await using var racha = await RachaAsync("preenchido");
        var (lia, ana, bia) = (racha.IdOf("Lia"), racha.IdOf("Ana"), racha.IdOf("Bia"));
        var created = await CreateAsync(racha, racha.Lia, new
        {
            description = "  Rodada   de chope ",
            date = Today,
            subtotal = 9000,
            serviceFeeBasisPoints = 1000,
            split = new { method = "shares", parts = new Dictionary<Guid, int> { [lia] = 2, [ana] = 1, [bia] = 0 } },
            payment = new { method = "several", amounts = new Dictionary<Guid, long> { [lia] = 5000, [ana] = 4900 } },
        });

        var expense = (await racha.Bia.GetFromJsonAsync<ExpenseResponse>(racha.Expense(created.Id), Cancellation))!;

        Assert.Equal("Rodada de chope", expense.Description);
        Assert.Equal((9000L, 1000, 900L, 9900L), (expense.Subtotal, expense.ServiceFeeBasisPoints, expense.Fee, expense.Total));
        Assert.Equal(SplitMethods.Shares, expense.Split.Method);
        // Quem tem 0 partes fica de fora, como se não tivesse sido marcado
        Assert.Equal(new Dictionary<Guid, int> { [lia] = 2, [ana] = 1 }.OrderBy(p => p.Key), expense.Split.Parts!.OrderBy(p => p.Key));
        Assert.Equal(PaymentMethods.Several, expense.Payment.Method);
        Assert.Equal(5000, expense.Payment.Amounts![lia]);
        Assert.Equal([6600L, 3300L], expense.Shares.Select(s => s.Total));
        // A Bia não lançou e não é admin: vê, mas não edita, e não desfaz o que não fez
        Assert.False(expense.CanEdit);
        Assert.Null(expense.UndoUntil);
    }

    [Fact]
    public async Task No_misto_quem_paga_o_que_consumiu_fica_fora_da_divisao()
    {
        await using var racha = await RachaAsync("misto");
        var (lia, ana, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Ana"), racha.IdOf("Bruno"), racha.IdOf("Bia"));

        // O Bar do Zé do protótipo: a Ana paga só os 2 refrigerantes, e o resto é dividido por três
        var expense = await CreateAsync(racha, racha.Lia, new
        {
            description = "Comanda",
            date = Today,
            subtotal = 19600,
            serviceFeeBasisPoints = 1000,
            split = new
            {
                method = "mixed",
                ownItems = new Dictionary<Guid, object[]> { [ana] = [new { description = "2 refrigerantes", cents = 1600 }] },
                division = new[] { lia, bruno, bia },
            },
            payment = new { method = "single", payer = lia },
        });

        Assert.Equal(21560, expense.Total);
        Assert.Equal(1760, expense.Shares.Single(s => s.MemberId == ana).Total);
        Assert.All(expense.Shares.Where(s => s.MemberId != ana), s => Assert.Equal(6600, s.Total));
        Assert.Equal("2 refrigerantes", expense.Split.OwnItems![ana][0].Description);
    }

    [Fact]
    public async Task A_previa_calcula_sem_salvar()
    {
        await using var racha = await RachaAsync("previa");
        var (lia, ana) = (racha.IdOf("Lia"), racha.IdOf("Ana"));

        var response = await racha.Bia.PostAsJsonAsync(racha.Expenses("/preview"), Equal(15400, lia, [lia, ana], fee: 1000), Cancellation);
        var preview = (await response.Content.ReadFromJsonAsync<PreviewResponse>(Cancellation))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((1540L, 16940L), (preview.Fee, preview.Total));
        Assert.Equal([8470L, 8470L], preview.Shares.Select(s => s.Total));
        Assert.Empty(await ListAsync(racha, racha.Lia));
        Assert.DoesNotContain(await HistoryAsync(racha), e => e.Type == GroupEventTypes.ExpenseAdded);
    }

    [Fact]
    public async Task Uma_conta_que_nao_fecha_volta_com_a_mensagem_do_motivo_e_nao_e_salva()
    {
        await using var racha = await RachaAsync("naofecha");
        var (lia, ana) = (racha.IdOf("Lia"), racha.IdOf("Ana"));
        var body = new
        {
            description = "Pizza",
            date = Today,
            subtotal = 10000,
            serviceFeeBasisPoints = 0,
            split = new { method = "amounts", amounts = new Dictionary<Guid, long> { [lia] = 5000, [ana] = 4700 } },
            payment = new { method = "single", payer = lia },
        };

        var preview = await racha.Lia.PostAsJsonAsync(racha.Expenses("/preview"), body, Cancellation);
        var create = await racha.Lia.PostAsJsonAsync(racha.Expenses(), body, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);
        Assert.Equal("Faltam R$ 3,00 pra fechar a conta.", await ErrorOf(preview));
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal("Faltam R$ 3,00 pra fechar a conta.", await ErrorOf(create));
        Assert.Empty(await ListAsync(racha, racha.Lia));
    }

    [Fact]
    public async Task Pedidos_mal_formados_sao_recusados_com_a_mensagem_de_cada_motivo()
    {
        await using var racha = await RachaAsync("recusados");
        var lia = racha.IdOf("Lia");
        var cases = new (object Body, string Message)[]
        {
            (Equal(1000, lia, [lia, Guid.NewGuid()]), "Essa pessoa não está no racha."),
            (Equal(1000, Guid.NewGuid(), [lia]), "Essa pessoa não está no racha."),
            (new { description = "Pizza", date = Today, subtotal = 1000, payment = new { method = "single", payer = lia } }, "Escolha como dividir a conta."),
            (new { description = "Pizza", date = Today, subtotal = 1000, split = new { method = "ao-acaso" }, payment = new { method = "single", payer = lia } }, "Escolha como dividir a conta."),
            (new { description = "Pizza", date = Today, subtotal = 1000, split = new { method = "equal", participants = new[] { lia } } }, "Escolha quem pagou."),
            (new { description = "Pizza", date = Today, subtotal = 1000, split = new { method = "equal", participants = new[] { lia } }, payment = new { method = "single" } }, "Escolha quem pagou."),
            (Equal(1000, lia, [lia], description: new string('a', 61)), "“O que foi?” pode ter até 60 caracteres."),
            (Equal(1000, lia, [lia], date: "2026-11-15"), "No racha rápido, a conta é sempre do dia em que foi lançada."),
            (new { description = "Pizza", subtotal = 1000, split = new { method = "equal", participants = new[] { lia } }, payment = new { method = "single", payer = lia } }, "Escolha o dia da conta."),
            (new { description = "Pizza", date = Today, subtotal = 1000, split = new { method = "items", items = new[] { new { description = new string('b', 61), cents = 1000, consumers = new[] { lia } } } }, payment = new { method = "single", payer = lia } }, "O nome de cada item pode ter até 60 caracteres."),
            (Equal(0, lia, [lia]), "Digite quanto deu a conta."),
            (Equal(1000, lia, [lia], fee: 3100), "A taxa de serviço vai de 0% a 30%."),
        };

        foreach (var (body, message) in cases)
        {
            var response = await racha.Lia.PostAsJsonAsync(racha.Expenses(), body, Cancellation);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(message, await ErrorOf(response));
        }
        Assert.Empty(await ListAsync(racha, racha.Lia));
    }

    [Fact]
    public async Task No_racha_fixo_a_data_vai_ate_hoje_e_cada_um_pagou_a_sua_parte_nao_existe()
    {
        await using var racha = await RachaAsync("fixo", kind: "ongoing");
        var lia = racha.IdOf("Lia");

        // A passagem comprada meses antes da viagem
        var old = await CreateAsync(racha, racha.Lia, Equal(50000, lia, [lia], description: "Passagem", date: "2026-03-02"));
        var future = await racha.Lia.PostAsJsonAsync(racha.Expenses(), Equal(1000, lia, [lia], date: "2026-11-25"), Cancellation);
        var each = await racha.Lia.PostAsJsonAsync(racha.Expenses(), new
        {
            description = "Mercado",
            date = Today,
            subtotal = 1000,
            split = new { method = "equal", participants = new[] { lia } },
            payment = new { method = "each" },
        }, Cancellation);

        Assert.Equal(new DateOnly(2026, 3, 2), old.Date);
        Assert.Equal("A data da conta precisa ser até hoje.", await ErrorOf(future));
        Assert.Equal("“Cada um pagou a sua parte” só existe no racha rápido.", await ErrorOf(each));
    }

    [Fact]
    public async Task No_racha_rapido_cada_um_pagou_a_sua_parte()
    {
        await using var racha = await RachaAsync("caixa");
        var (lia, ana) = (racha.IdOf("Lia"), racha.IdOf("Ana"));

        var expense = await CreateAsync(racha, racha.Lia, new
        {
            description = "Caixa",
            date = Today,
            subtotal = 3000,
            serviceFeeBasisPoints = 1000,
            split = new { method = "equal", participants = new[] { lia, ana } },
            payment = new { method = "each" },
        });

        Assert.All(expense.Shares, s => Assert.Equal(s.Total, s.Paid));
    }

    [Fact]
    public async Task Quem_nao_esta_no_racha_nao_ve_nem_lanca_contas()
    {
        await using var racha = await RachaAsync("fora");
        var lia = racha.IdOf("Lia");
        var expense = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia]));

        var list = await racha.Caio.GetAsync(racha.Expenses(), Cancellation);
        var get = await racha.Caio.GetAsync(racha.Expense(expense.Id), Cancellation);
        var create = await racha.Caio.PostAsJsonAsync(racha.Expenses(), Equal(1000, lia, [lia]), Cancellation);
        var preview = await racha.Caio.PostAsJsonAsync(racha.Expenses("/preview"), Equal(1000, lia, [lia]), Cancellation);
        var edit = await racha.Caio.PutAsJsonAsync(racha.Expense(expense.Id), Equal(2000, lia, [lia], version: 1), Cancellation);
        var delete = await DeleteAsync(racha, racha.Caio, expense);

        Assert.All([list, get, create, preview, edit, delete], r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal("Esse racha não existe ou você não está nele.", await ErrorOf(get));
        Assert.Single(await ListAsync(racha, racha.Lia));
    }

    [Fact]
    public async Task Editar_guarda_o_que_mudou_no_historico_e_sobe_a_versao()
    {
        await using var racha = await RachaAsync("editar");
        var (lia, ana, bruno) = (racha.IdOf("Lia"), racha.IdOf("Ana"), racha.IdOf("Bruno"));
        var expense = await CreateAsync(racha, racha.Lia, Equal(12000, lia, [lia, ana, bruno], description: "Pousada"));

        var response = await racha.Lia.PutAsJsonAsync(racha.Expense(expense.Id), new
        {
            description = "Pousada",
            date = Today,
            subtotal = 12500,
            serviceFeeBasisPoints = 0,
            split = new { method = "shares", parts = new Dictionary<Guid, int> { [lia] = 2, [ana] = 1, [bruno] = 2 } },
            payment = new { method = "single", payer = bruno },
            version = expense.Version,
        }, Cancellation);
        var edited = (await response.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, edited.Version);
        Assert.Equal([5000L, 2500L, 5000L], edited.Shares.Select(s => s.Total));
        var entry = (await HistoryAsync(racha))[0];
        Assert.Equal(GroupEventTypes.ExpenseChanged, entry.Type);
        Assert.Equal("Pousada", entry.Data.GetProperty("description").GetString());
        var changes = entry.Data.GetProperty("changes").EnumerateArray().ToDictionary(c => c.GetProperty("field").GetString()!);
        Assert.Equal(["total", "split", "payment"], changes.Keys);
        Assert.Equal((12000, 12500), (changes["total"].GetProperty("from").GetInt64(), changes["total"].GetProperty("to").GetInt64()));
        Assert.Equal(("equal", "shares"), (changes["split"].GetProperty("from").GetString(), changes["split"].GetProperty("to").GetString()));
        Assert.Equal("Bruno", changes["payment"].GetProperty("payers")[0].GetString());
        // Só o que mudou: os valores de cada pessoa ficam na conta (decisão de 20/11/2026)
        Assert.False(entry.Data.TryGetProperty("shares", out _));
    }

    [Fact]
    public async Task Editar_sem_mudar_nada_nao_entra_no_historico()
    {
        await using var racha = await RachaAsync("semmudar");
        var lia = racha.IdOf("Lia");
        var expense = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia]));
        var events = (await HistoryAsync(racha)).Count;

        var response = await racha.Lia.PutAsJsonAsync(racha.Expense(expense.Id), Equal(1000, lia, [lia], version: 1), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!.Version);
        Assert.Equal(events, (await HistoryAsync(racha)).Count);
    }

    [Fact]
    public async Task Quem_edita_uma_versao_velha_e_avisado_de_que_a_conta_mudou()
    {
        await using var racha = await RachaAsync("versao");
        var lia = racha.IdOf("Lia");
        var expense = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia]));
        await racha.Lia.PutAsJsonAsync(racha.Expense(expense.Id), Equal(2000, lia, [lia], version: 1), Cancellation);

        var stale = await racha.Lia.PutAsJsonAsync(racha.Expense(expense.Id), Equal(3000, lia, [lia], version: 1), Cancellation);
        var staleDelete = await DeleteAsync(racha, racha.Lia, expense);
        var noVersion = await racha.Lia.PutAsJsonAsync(racha.Expense(expense.Id), Equal(3000, lia, [lia]), Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("Essa conta mudou enquanto você editava. Veja como ela ficou.", await ErrorOf(stale));
        Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noVersion.StatusCode);
        Assert.Equal(2000, (await racha.Lia.GetFromJsonAsync<ExpenseResponse>(racha.Expense(expense.Id), Cancellation))!.Total);
    }

    [Fact]
    public async Task Duas_edicoes_ao_mesmo_tempo_so_a_primeira_passa()
    {
        await using var racha = await RachaAsync("aomesmotempo");
        var (lia, bia) = (racha.IdOf("Lia"), racha.IdOf("Bia"));
        // A Bia lança; ela e a Lia (admin) editam a mesma versão ao mesmo tempo
        var expense = await CreateAsync(racha, racha.Bia, Equal(1000, bia, [lia, bia]));

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(i =>
                (i % 2 == 0 ? racha.Lia : racha.Bia).PutAsJsonAsync(racha.Expense(expense.Id), Equal(2000 + i, bia, [lia, bia], version: 1), Cancellation)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(2, (await racha.Lia.GetFromJsonAsync<ExpenseResponse>(racha.Expense(expense.Id), Cancellation))!.Version);
    }

    [Fact]
    public async Task So_quem_lancou_ou_um_admin_edita_e_apaga()
    {
        await using var racha = await RachaAsync("permissao");
        var (lia, bia) = (racha.IdOf("Lia"), racha.IdOf("Bia"));
        var lias = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia, bia]));
        var bias = await CreateAsync(racha, racha.Bia, Equal(1000, bia, [lia, bia], description: "Uber"));

        var biaEdits = await racha.Bia.PutAsJsonAsync(racha.Expense(lias.Id), Equal(5000, lia, [lia, bia], version: 1), Cancellation);
        var biaDeletes = await DeleteAsync(racha, racha.Bia, lias);
        var biaEditsHers = await racha.Bia.PutAsJsonAsync(racha.Expense(bias.Id), Equal(1200, bia, [lia, bia], description: "Uber", version: 1), Cancellation);
        var adminEdits = await racha.Lia.PutAsJsonAsync(racha.Expense(bias.Id), Equal(1300, bia, [lia, bia], description: "Uber", version: 2), Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, biaEdits.StatusCode);
        Assert.Equal("Só quem lançou a conta ou um admin pode mudar a conta.", await ErrorOf(biaEdits));
        Assert.Equal(HttpStatusCode.Forbidden, biaDeletes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, biaEditsHers.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminEdits.StatusCode);
        // Quem edita não toma o lugar de quem lançou: o centavo que sobra continua sendo da Bia
        var edited = (await adminEdits.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!;
        Assert.Equal(bia, edited.CreatedById);
        Assert.Equal(bia, edited.Shares[0].MemberId);
    }

    [Fact]
    public async Task Apagar_tira_a_conta_e_o_historico_guarda_a_parte_de_cada_pessoa()
    {
        await using var racha = await RachaAsync("apagar");
        var (lia, ana) = (racha.IdOf("Lia"), racha.IdOf("Ana"));
        var expense = await CreateAsync(racha, racha.Lia, Equal(8000, lia, [lia, ana]));

        var response = await DeleteAsync(racha, racha.Lia, expense);
        var undo = (await response.Content.ReadFromJsonAsync<UndoResponse>(Cancellation))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, undo.Version);
        Assert.Empty(await ListAsync(racha, racha.Lia));
        var gone = await racha.Lia.GetAsync(racha.Expense(expense.Id), Cancellation);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal("Essa conta não existe mais. Alguém pode ter apagado.", await ErrorOf(gone));
        var entry = (await HistoryAsync(racha))[0];
        Assert.Equal(GroupEventTypes.ExpenseDeleted, entry.Type);
        Assert.Equal(8000, entry.Data.GetProperty("total").GetInt64());
        var shares = entry.Data.GetProperty("shares").EnumerateArray().ToList();
        Assert.Equal(["Lia", "Ana"], shares.Select(s => s.GetProperty("name").GetString()));
        Assert.Equal([4000L, 4000L], shares.Select(s => s.GetProperty("total").GetInt64()));
    }

    [Fact]
    public async Task Desfazer_traz_de_volta_a_conta_apagada()
    {
        await using var racha = await RachaAsync("desfazerapagar");
        var lia = racha.IdOf("Lia");
        var expense = await CreateAsync(racha, racha.Lia, Equal(8000, lia, [lia]));
        var deleted = (await (await DeleteAsync(racha, racha.Lia, expense)).Content.ReadFromJsonAsync<UndoResponse>(Cancellation))!;

        var response = await UndoAsync(racha, racha.Lia, expense.Id, deleted.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var back = Assert.Single(await ListAsync(racha, racha.Lia));
        Assert.Equal((8000L, 3), (back.Total, back.Version));
        var entry = (await HistoryAsync(racha))[0];
        Assert.Equal(GroupEventTypes.ExpenseUndone, entry.Type);
        Assert.Equal(UndoKinds.Deleted, entry.Data.GetProperty("undone").GetString());
    }

    [Fact]
    public async Task Desfazer_o_lancamento_tira_a_conta()
    {
        await using var racha = await RachaAsync("desfazerlancar");
        var lia = racha.IdOf("Lia");
        var expense = await CreateAsync(racha, racha.Lia, Equal(8000, lia, [lia]));

        var response = await UndoAsync(racha, racha.Lia, expense.Id, expense.Version);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await ListAsync(racha, racha.Lia));
        var history = await HistoryAsync(racha);
        Assert.Equal([GroupEventTypes.ExpenseUndone, GroupEventTypes.ExpenseAdded], history.Take(2).Select(e => e.Type));
        Assert.Equal(UndoKinds.Added, history[0].Data.GetProperty("undone").GetString());
    }

    [Fact]
    public async Task Desfazer_a_edicao_volta_a_conta_como_estava()
    {
        await using var racha = await RachaAsync("desfazereditar");
        var (lia, ana) = (racha.IdOf("Lia"), racha.IdOf("Ana"));
        var expense = await CreateAsync(racha, racha.Lia, Equal(9000, lia, [lia, ana], description: "Pizza"));
        var edit = await racha.Lia.PutAsJsonAsync(racha.Expense(expense.Id), Equal(12000, ana, [lia], description: "Pizza grande", version: 1), Cancellation);
        var edited = (await edit.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!;

        var response = await UndoAsync(racha, racha.Lia, expense.Id, edited.Version);
        var back = (await response.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("Pizza", 9000L, 3), (back.Description, back.Total, back.Version));
        Assert.Equal([lia, ana], back.Shares.Select(s => s.MemberId));
        Assert.Equal([4500L, 4500L], back.Shares.Select(s => s.Total));
        Assert.Equal(SplitMethods.Equal, back.Split.Method);
        Assert.Equal(lia, back.Payment.Payer);
        Assert.Null(back.UndoUntil);
    }

    [Fact]
    public async Task So_quem_fez_desfaz_logo_depois_e_se_ninguem_mexeu_na_conta()
    {
        await using var racha = await RachaAsync("quemdesfaz");
        var (lia, bia) = (racha.IdOf("Lia"), racha.IdOf("Bia"));
        var first = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia, bia]));
        var second = await CreateAsync(racha, racha.Lia, Equal(2000, lia, [lia, bia]));
        var third = await CreateAsync(racha, racha.Lia, Equal(3000, lia, [lia, bia]));

        var byOther = await UndoAsync(racha, racha.Bia, first.Id, first.Version);
        // Alguém mudou a conta depois: desfazer agora apagaria a mudança da outra pessoa
        await racha.Lia.PutAsJsonAsync(racha.Expense(second.Id), Equal(2500, lia, [lia, bia], version: 1), Cancellation);
        var afterChange = await UndoAsync(racha, racha.Lia, second.Id, second.Version);
        racha.App.Time.Advance(ExpenseService.UndoWindow + TimeSpan.FromSeconds(1));
        var late = await UndoAsync(racha, racha.Lia, third.Id, third.Version);

        Assert.Equal(HttpStatusCode.Forbidden, byOther.StatusCode);
        Assert.Equal("Só quem fez a mudança pode desfazer.", await ErrorOf(byOther));
        Assert.Equal(HttpStatusCode.Conflict, afterChange.StatusCode);
        Assert.Equal("Essa conta mudou enquanto você editava. Veja como ela ficou.", await ErrorOf(afterChange));
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("Não dá mais pra desfazer. Para voltar atrás, edite a conta.", await ErrorOf(late));
        Assert.Equal(3, (await ListAsync(racha, racha.Lia)).Count);
    }

    [Fact]
    public async Task A_conta_fica_como_foi_lancada_sem_ser_recalculada()
    {
        await using var racha = await RachaAsync("comolancada");
        var (lia, ana, bruno) = (racha.IdOf("Lia"), racha.IdOf("Ana"), racha.IdOf("Bruno"));
        var expense = await CreateAsync(racha, racha.Lia, Equal(10000, lia, [lia, ana, bruno]));
        // Como se a conta tivesse sido lançada com uma regra antiga, que dava o centavo ao Bruno
        await using (var db = database.CreateContext())
        {
            await db.ExpenseShares.Where(s => s.ExpenseId == expense.Id && s.MemberId == lia).ExecuteUpdateAsync(set => set.SetProperty(s => s.Total, 3333).SetProperty(s => s.Consumption, 3333), Cancellation);
            await db.ExpenseShares.Where(s => s.ExpenseId == expense.Id && s.MemberId == bruno).ExecuteUpdateAsync(set => set.SetProperty(s => s.Total, 3334).SetProperty(s => s.Consumption, 3334), Cancellation);
        }

        var seen = (await racha.Lia.GetFromJsonAsync<ExpenseResponse>(racha.Expense(expense.Id), Cancellation))!;

        Assert.Equal([3333L, 3333L, 3334L], seen.Shares.Select(s => s.Total));
    }

    [Fact]
    public async Task Um_nome_que_esta_numa_conta_nao_sai_do_racha()
    {
        await using var racha = await RachaAsync("nomepreso");
        var (lia, bruno) = (racha.IdOf("Lia"), racha.IdOf("Bruno"));
        var expense = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia, bruno]));
        var member = Url($"/api/groups/{racha.Group.Id}/members/{bruno}");

        var blocked = await racha.Lia.DeleteAsync(member, Cancellation);
        // Com a conta apagada (mesmo ainda dentro do tempo de desfazer), o nome pode sair
        await DeleteAsync(racha, racha.Lia, expense);
        var removed = await racha.Lia.DeleteAsync(member, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("Esse nome está em contas do racha, então não pode sair da lista.", await ErrorOf(blocked));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.Expenses.AnyAsync(e => e.Id == expense.Id, Cancellation));
    }

    [Fact]
    public async Task Um_racha_com_contas_nao_pode_ser_apagado()
    {
        await using var racha = await RachaAsync("rachapreso");
        var lia = racha.IdOf("Lia");
        var expense = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia]));
        var group = Url($"/api/groups/{racha.Group.Id}");

        var blocked = await racha.Lia.DeleteAsync(group, Cancellation);
        await DeleteAsync(racha, racha.Lia, expense);
        var deleted = await racha.Lia.DeleteAsync(group, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("Esse racha tem contas lançadas. Por enquanto, apague as contas antes de apagar o racha.", await ErrorOf(blocked));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        // Apagar o racha leva junto a conta apagada que estava guardada para desfazer
        await using var db = database.CreateContext();
        Assert.False(await db.Expenses.AnyAsync(e => e.GroupId == racha.Group.Id, Cancellation));
    }

    [Fact]
    public async Task A_limpeza_apaga_de_vez_as_contas_que_nao_da_mais_para_desfazer()
    {
        await using var racha = await RachaAsync("limpeza");
        var lia = racha.IdOf("Lia");
        var old = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia]));
        await DeleteAsync(racha, racha.Lia, old);
        racha.App.Time.Advance(ExpenseService.UndoWindow + TimeSpan.FromSeconds(1));
        var recent = await CreateAsync(racha, racha.Lia, Equal(2000, lia, [lia]));
        await DeleteAsync(racha, racha.Lia, recent);

        await racha.App.Services.GetRequiredService<ExpiredRecordsCleanup>().RunOnceAsync(Cancellation);

        await using var db = database.CreateContext();
        Assert.False(await db.Expenses.AnyAsync(e => e.Id == old.Id, Cancellation));
        Assert.True(await db.Expenses.AnyAsync(e => e.Id == recent.Id, Cancellation));
    }

    [Fact]
    public async Task O_racha_tem_no_maximo_mil_contas()
    {
        await using var racha = await RachaAsync("milcontas");
        var lia = racha.IdOf("Lia");
        var now = racha.App.Time.Now;
        await using (var db = database.CreateContext())
        {
            db.Expenses.AddRange(Enumerable.Range(0, Expense.MaxPerGroup).Select(i => new Expense
            {
                Id = Guid.CreateVersion7(now),
                GroupId = racha.Group.Id,
                Description = $"Conta {i}",
                Date = new DateOnly(2026, 11, 19),
                Subtotal = 100,
                Total = 100,
                Split = "{}",
                Payment = "{}",
                CreatedAt = now,
                UpdatedAt = now,
            }));
            await db.SaveChangesAsync(Cancellation);
        }

        var response = await racha.Lia.PostAsJsonAsync(racha.Expenses(), Equal(1000, lia, [lia]), Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("O racha pode ter até 1.000 contas.", await ErrorOf(response));
    }

    [Fact]
    public async Task O_saldo_de_cada_pessoa_soma_as_contas_e_aparece_no_inicio()
    {
        await using var racha = await RachaAsync("saldos");
        var (lia, ana, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Ana"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        await CreateAsync(racha, racha.Lia, Equal(9000, lia, [lia, ana, bruno]));
        await CreateAsync(racha, racha.Bia, Equal(3000, bia, [lia, bia], description: "Uber"));
        // A conta apagada não conta
        var deleted = await CreateAsync(racha, racha.Lia, Equal(50000, lia, [lia, ana]));
        await DeleteAsync(racha, racha.Lia, deleted);

        var balances = (await racha.Bia.GetFromJsonAsync<List<BalanceResponse>>(Url($"/api/groups/{racha.Group.Id}/balances"), Cancellation))!;
        var byId = balances.ToDictionary(b => b.MemberId);
        var outside = await racha.Caio.GetAsync(Url($"/api/groups/{racha.Group.Id}/balances"), Cancellation);
        var home = (await racha.Lia.GetFromJsonAsync<List<GroupSummaryResponse>>(Url("/api/groups"), Cancellation))!;

        // A Lia pagou 90 e consumiu 30 + 15; a Bia pagou 30 e consumiu 15
        Assert.Equal((9000L, 4500L, 4500L), (byId[lia].Paid, byId[lia].Consumed, byId[lia].Balance));
        Assert.Equal(-3000, byId[ana].Balance);
        Assert.Equal(-3000, byId[bruno].Balance);
        Assert.Equal(1500, byId[bia].Balance);
        Assert.Equal(0, balances.Sum(b => b.Balance));
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        var summary = Assert.Single(home);
        Assert.Equal((2, 4500L), (summary.Expenses, summary.YourBalance));
        var list = await ListAsync(racha, racha.Lia);
        Assert.Equal(PaymentMethods.OnePayer, list[0].PaymentMethod);
    }

    [Fact]
    public async Task O_historico_e_as_respostas_nao_trazem_o_e_mail_de_ninguem()
    {
        await using var racha = await RachaAsync("privacidade");
        var (lia, ana) = (racha.IdOf("Lia"), racha.IdOf("Ana"));
        var expense = await CreateAsync(racha, racha.Lia, Equal(1000, lia, [lia, ana]));
        await DeleteAsync(racha, racha.Lia, expense);

        var history = JsonSerializer.Serialize(await HistoryAsync(racha));
        var list = await racha.Lia.GetStringAsync(racha.Expenses(), Cancellation);

        Assert.DoesNotContain("@exemplo.com", history, StringComparison.Ordinal);
        Assert.DoesNotContain("@exemplo.com", list, StringComparison.Ordinal);
    }
}
