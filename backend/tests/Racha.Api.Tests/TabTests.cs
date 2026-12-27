using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Tabs;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>A comanda aberta: anotar, mudar, tirar e desfazer pedidos, e fechar a conta.</summary>
public sealed class TabTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AlineAndBruno = ["Aline", "Bruno"];

    // O relógio dos testes começa em 19/11/2026, ao meio-dia em UTC
    private const string Today = "2026-11-19";

    private static Uri Url(string path) => new(path, UriKind.Relative);

    /// <summary>
    /// Um racha da Lia (admin) com a Aline e o Bruno, só com o nome. A Bia entra pelo convite (tem
    /// conta, não é admin). O Caio tem conta, mas não está no racha.
    /// </summary>
    private sealed class TestRacha : IAsyncDisposable
    {
        public required RachaApp App { get; init; }
        public required HttpClient Lia { get; init; }
        public required HttpClient Bia { get; init; }
        public required HttpClient Caio { get; init; }
        public required GroupResponse Group { get; init; }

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

    private async Task<TestRacha> RachaAsync(string prefix, string kind = "quick")
    {
        var app = new RachaApp(database);
        var (lia, bia, caio) = (app.CreateApiClient(), app.CreateApiClient(), app.CreateApiClient());
        foreach (var (client, name) in new[] { (lia, "Lia"), (bia, "Bia"), (caio, "Caio") })
        {
            await app.LoginAsync(client, $"{prefix}-{name.ToLowerInvariant()}@exemplo.com");
            await client.PatchAsJsonAsync(Routes.Me, new { name }, Cancellation);
        }
        var created = await lia.PostAsJsonAsync(Url("/api/groups"), new { name = "Bar do Zé", kind, people = AlineAndBruno }, Cancellation);
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>(Cancellation))!;
        var invite = (await lia.GetFromJsonAsync<InviteResponse>(Url($"/api/groups/{group.Id}/invite"), Cancellation))!;
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await bia.PostAsJsonAsync(Url($"/api/invites/{invite.Url.Split("/c/")[1]}/join"), new { name = "Bia" }, Cancellation);
        var full = (await lia.GetFromJsonAsync<GroupResponse>(Url($"/api/groups/{group.Id}"), Cancellation))!;
        return new TestRacha { App = app, Lia = lia, Bia = bia, Caio = caio, Group = full };
    }

    private static Task<HttpResponseMessage> AddAsync(TestRacha racha, HttpClient client, string? description, long amount, Guid[] consumers) =>
        client.PostAsJsonAsync(racha.Path("/tab/orders"), new { description, amount, consumers }, Cancellation);

    private static async Task<OrderResponse> AddedAsync(TestRacha racha, HttpClient client, string? description, long amount, Guid[] consumers)
    {
        var response = await AddAsync(racha, client, description, amount, consumers);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        racha.App.Time.Advance(TimeSpan.FromSeconds(1));
        return (await response.Content.ReadFromJsonAsync<OrderResponse>(Cancellation))!;
    }

    private static async Task<TabResponse> TabAsync(TestRacha racha, HttpClient? client = null) =>
        (await (client ?? racha.Lia).GetFromJsonAsync<TabResponse>(racha.Path("/tab"), Cancellation))!;

    /// <summary>Fecha a conta como o site faz: os pedidos viram os itens, e a Lia pagou tudo.</summary>
    private static Task<HttpResponseMessage> CloseAsync(TestRacha racha, HttpClient client, IReadOnlyList<OrderResponse> orders) =>
        client.PostAsJsonAsync(racha.Path("/tab/close"), new
        {
            expense = new
            {
                description = "Comanda",
                date = Today,
                subtotal = orders.Sum(o => o.Amount),
                serviceFeeBasisPoints = 0,
                split = new { method = "items", items = orders.Select(o => new { description = o.Description, cents = o.Amount, consumers = o.Consumers }) },
                payment = new { method = "single", payer = racha.IdOf("Lia") },
            },
            orders = orders.Select(o => new { id = o.Id, version = o.Version }),
        }, Cancellation);

    private static async Task<List<HistoryEntryResponse>> HistoryAsync(TestRacha racha) =>
        (await racha.Lia.GetFromJsonAsync<List<HistoryEntryResponse>>(racha.Path("/history"), Cancellation))!;

    private static async Task<GroupSummaryResponse> HomeAsync(TestRacha racha) =>
        (await racha.Lia.GetFromJsonAsync<List<GroupSummaryResponse>>(Url("/api/groups"), Cancellation))!.Single(g => g.Id == racha.Group.Id);

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task Qualquer_pessoa_anota_e_o_primeiro_pedido_abre_a_comanda()
    {
        await using var racha = await RachaAsync("anotar");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        var balde = await AddedAsync(racha, racha.Lia, "  Balde   de cerveja ", 4500, [lia, aline]);
        await AddedAsync(racha, racha.Bia, "", 3000, [bia]);

        var tab = await TabAsync(racha, racha.Bia);
        var history = await HistoryAsync(racha);

        Assert.Equal("Balde de cerveja", balde.Description);
        Assert.Equal([lia, aline], balde.Consumers);
        Assert.NotNull(balde.UndoUntil);
        Assert.Equal((2, 7500L), (tab.Orders.Count, tab.Total));
        // Sem nome, o pedido fica sem descrição (o site mostra "Pedido 2")
        Assert.Null(tab.Orders[1].Description);
        // Só quem anotou desfaz
        Assert.Null(tab.Orders[0].UndoUntil);
        // O histórico vem do mais recente para o mais antigo: a comanda abriu antes do primeiro pedido
        var types = history.Select(e => e.Type).Where(t => t is GroupEventTypes.TabOpened or GroupEventTypes.OrderAdded).ToList();
        Assert.Equal([GroupEventTypes.OrderAdded, GroupEventTypes.OrderAdded, GroupEventTypes.TabOpened], types);
        var added = history.Where(e => e.Type == GroupEventTypes.OrderAdded).Select(e => e.Data.GetProperty("amount").GetInt64()).ToList();
        Assert.Equal([3000L, 4500L], added);
        Assert.Equal(7500, (await HomeAsync(racha)).OpenTab);
    }

    [Theory]
    [InlineData(0L, "O valor precisa ser maior que zero.")]
    [InlineData(100_000_001L, "Um pedido pode ser de até R$ 1.000.000,00.")]
    public async Task O_valor_do_pedido_e_conferido(long amount, string message)
    {
        await using var racha = await RachaAsync($"valor{amount}");
        var response = await AddAsync(racha, racha.Lia, "Balde", amount, [racha.IdOf("Lia")]);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(message, await ErrorOf(response));
    }

    [Fact]
    public async Task O_pedido_precisa_de_quem_pediu_e_de_um_nome_curto()
    {
        await using var racha = await RachaAsync("conferir");
        var lia = racha.IdOf("Lia");

        var nobody = await AddAsync(racha, racha.Lia, "Balde", 1000, []);
        var stranger = await AddAsync(racha, racha.Lia, "Balde", 1000, [Guid.NewGuid()]);
        var longName = await AddAsync(racha, racha.Lia, new string('a', 61), 1000, [lia]);
        var outsider = await AddAsync(racha, racha.Caio, "Balde", 1000, [lia]);

        Assert.Equal("Toque em quem pediu.", await ErrorOf(nobody));
        Assert.Equal("Essa pessoa não está no racha.", await ErrorOf(stranger));
        Assert.Equal("“O que chegou?” pode ter até 60 caracteres.", await ErrorOf(longName));
        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await racha.Caio.GetAsync(racha.Path("/tab"), Cancellation)).StatusCode);
    }

    [Fact]
    public async Task A_comanda_e_so_do_racha_rapido()
    {
        await using var racha = await RachaAsync("fixo", kind: "ongoing");
        var response = await AddAsync(racha, racha.Lia, "Balde", 1000, [racha.IdOf("Lia")]);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("A comanda é só do racha rápido.", await ErrorOf(response));
    }

    [Fact]
    public async Task Qualquer_pessoa_muda_um_pedido_e_a_segunda_mudanca_ao_mesmo_tempo_e_avisada()
    {
        await using var racha = await RachaAsync("mudar");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        var balde = await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia]);

        var byBia = await racha.Bia.PutAsJsonAsync(
            racha.Path($"/tab/orders/{balde.Id}"), new { description = "Balde", amount = 5000, consumers = new[] { lia, aline }, version = balde.Version }, Cancellation);
        var stale = await racha.Lia.PutAsJsonAsync(
            racha.Path($"/tab/orders/{balde.Id}"), new { description = "Balde", amount = 4000, consumers = new[] { lia }, version = balde.Version }, Cancellation);

        Assert.Equal(HttpStatusCode.OK, byBia.StatusCode);
        var changed = (await byBia.Content.ReadFromJsonAsync<OrderResponse>(Cancellation))!;
        Assert.Equal((5000L, 2), (changed.Amount, changed.Version));
        Assert.Equal([lia, aline], changed.Consumers);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("Esse pedido mudou enquanto você editava. Veja como ele ficou.", await ErrorOf(stale));
        var line = (await HistoryAsync(racha)).First(e => e.Type == GroupEventTypes.OrderChanged);
        Assert.Equal(bia, line.ActorId);
        Assert.Equal("Balde", line.Data.GetProperty("description").GetString());
        var amount = line.Data.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == "amount");
        Assert.Equal((4500L, 5000L), (amount.GetProperty("from").GetInt64(), amount.GetProperty("to").GetInt64()));
    }

    [Fact]
    public async Task Tirar_um_pedido_e_desfazer_traz_de_volta_e_so_quem_fez_desfaz()
    {
        await using var racha = await RachaAsync("tirar");
        var lia = racha.IdOf("Lia");
        var balde = await AddedAsync(racha, racha.Bia, "Balde", 4500, [lia]);

        var removed = await racha.Lia.DeleteAsync(racha.Path($"/tab/orders/{balde.Id}?version={balde.Version}"), Cancellation);
        var undo = (await removed.Content.ReadFromJsonAsync<UndoResponse>(Cancellation))!;
        var afterRemove = await TabAsync(racha);
        var byBia = await racha.Bia.PostAsJsonAsync(racha.Path($"/tab/orders/{balde.Id}/undo"), new { version = undo.Version }, Cancellation);
        var byLia = await racha.Lia.PostAsJsonAsync(racha.Path($"/tab/orders/{balde.Id}/undo"), new { version = undo.Version }, Cancellation);

        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Empty(afterRemove.Orders);
        Assert.Equal(HttpStatusCode.Forbidden, byBia.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byLia.StatusCode);
        Assert.Single((await TabAsync(racha)).Orders);
        var types = (await HistoryAsync(racha)).Select(e => e.Type).ToList();
        Assert.Contains(GroupEventTypes.OrderRemoved, types);
        Assert.Contains(GroupEventTypes.OrderUndone, types);
    }

    [Fact]
    public async Task Desfazer_o_anotar_tira_o_pedido()
    {
        await using var racha = await RachaAsync("desanotar");
        var balde = await AddedAsync(racha, racha.Lia, "Balde", 4500, [racha.IdOf("Lia")]);

        var undo = await racha.Lia.PostAsJsonAsync(racha.Path($"/tab/orders/{balde.Id}/undo"), new { version = balde.Version }, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, undo.StatusCode);
        Assert.Empty((await TabAsync(racha)).Orders);
        Assert.Null((await HomeAsync(racha)).OpenTab);
    }

    [Fact]
    public async Task Fechar_a_conta_lanca_a_conta_e_esvazia_a_comanda()
    {
        await using var racha = await RachaAsync("fechar");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        var orders = new[]
        {
            await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia, aline]),
            await AddedAsync(racha, racha.Bia, "Porção", 3000, [bia]),
        };

        // Qualquer pessoa do racha fecha a conta (decisão de 03/12/2026)
        var response = await CloseAsync(racha, racha.Bia, orders);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var closed = (await response.Content.ReadFromJsonAsync<TabCloseResponse>(Cancellation))!;
        Assert.Equal((7500L, bia), (closed.Expense.Total, closed.Expense.CreatedById));
        Assert.Empty(closed.Left);
        Assert.Empty((await TabAsync(racha)).Orders);
        Assert.Null((await HomeAsync(racha)).OpenTab);
        var settlement = (await racha.Lia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;
        Assert.Equal([(bia, lia, 3000L), (aline, lia, 2250L)], settlement.Debts.Select(d => (d.From, d.To, d.Amount)));
        // O histórico registra o fechamento no lugar do lançamento
        var history = await HistoryAsync(racha);
        var line = history.Single(e => e.Type == GroupEventTypes.TabClosed);
        Assert.Equal((2, 7500L), (line.Data.GetProperty("orders").GetInt32(), line.Data.GetProperty("total").GetInt64()));
        Assert.DoesNotContain(history, e => e.Type == GroupEventTypes.ExpenseAdded);
    }

    [Fact]
    public async Task Um_pedido_anotado_enquanto_alguem_fecha_fica_na_comanda()
    {
        await using var racha = await RachaAsync("durante");
        var lia = racha.IdOf("Lia");
        var seen = new[] { await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia]) };
        // A Bia anota depois que a Lia abriu o fechamento
        var late = await AddedAsync(racha, racha.Bia, "Água", 800, [racha.IdOf("Bia")]);

        var response = await CloseAsync(racha, racha.Lia, seen);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var closed = (await response.Content.ReadFromJsonAsync<TabCloseResponse>(Cancellation))!;
        Assert.Equal([late.Id], closed.Left.Select(o => o.Id));
        Assert.Equal([late.Id], (await TabAsync(racha)).Orders.Select(o => o.Id));
    }

    [Fact]
    public async Task Um_pedido_mudado_ou_tirado_no_meio_do_fechamento_faz_conferir_de_novo()
    {
        await using var racha = await RachaAsync("conferirdenovo");
        var lia = racha.IdOf("Lia");
        var balde = await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia]);
        var agua = await AddedAsync(racha, racha.Lia, "Água", 800, [lia]);
        await racha.Bia.PutAsJsonAsync(
            racha.Path($"/tab/orders/{balde.Id}"), new { description = "Balde", amount = 5000, consumers = new[] { lia }, version = balde.Version }, Cancellation);
        await racha.Bia.DeleteAsync(racha.Path($"/tab/orders/{agua.Id}?version={agua.Version}"), Cancellation);

        var changed = await CloseAsync(racha, racha.Lia, [balde]);
        var removed = await CloseAsync(racha, racha.Lia, [agua]);

        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Equal("A comanda mudou enquanto você fechava a conta. Confira os pedidos de novo.", await ErrorOf(changed));
        Assert.Equal(HttpStatusCode.Conflict, removed.StatusCode);
        Assert.Empty((await racha.Lia.GetFromJsonAsync<List<ExpenseSummaryResponse>>(racha.Path("/expenses"), Cancellation))!);
    }

    [Fact]
    public async Task Duas_pessoas_fechando_ao_mesmo_tempo_lancam_uma_conta_so()
    {
        await using var racha = await RachaAsync("doisfechando");
        var lia = racha.IdOf("Lia");
        var orders = new[] { await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia]) };

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CloseAsync(racha, racha.Lia, orders)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single((await racha.Lia.GetFromJsonAsync<List<ExpenseSummaryResponse>>(racha.Path("/expenses"), Cancellation))!);
    }

    [Fact]
    public async Task Desfazer_o_lancamento_devolve_os_pedidos_para_a_comanda()
    {
        await using var racha = await RachaAsync("devolver");
        var lia = racha.IdOf("Lia");
        var orders = new[] { await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia]), await AddedAsync(racha, racha.Lia, "Água", 800, [lia]) };
        var closed = (await (await CloseAsync(racha, racha.Lia, orders)).Content.ReadFromJsonAsync<TabCloseResponse>(Cancellation))!;

        var undo = await racha.Lia.PostAsJsonAsync(racha.Path($"/expenses/{closed.Expense.Id}/undo"), new { version = closed.Expense.Version }, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, undo.StatusCode);
        var tab = await TabAsync(racha);
        Assert.Equal(orders.Select(o => o.Id), tab.Orders.Select(o => o.Id));
        Assert.Empty((await racha.Lia.GetFromJsonAsync<List<ExpenseSummaryResponse>>(racha.Path("/expenses"), Cancellation))!);
    }

    [Fact]
    public async Task Com_a_comanda_aberta_o_racha_nao_se_encerra_e_anotar_reabre()
    {
        await using var racha = await RachaAsync("naoencerra");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        var first = new[] { await AddedAsync(racha, racha.Lia, "Balde", 4000, [lia, aline]) };
        await CloseAsync(racha, racha.Lia, first);
        // Com a dívida em aberto, a Lia encerra com pendência
        Assert.Equal(HttpStatusCode.NoContent, (await racha.Lia.PostAsync(racha.Path("/close"), null, Cancellation)).StatusCode);
        Assert.Equal(SettlementStatus.ClosedWithPending, (await HomeAsync(racha)).Status);

        // Anotar reabre, e com a comanda aberta não dá para encerrar de novo
        await AddedAsync(racha, racha.Lia, "Água", 800, [lia]);
        var settlement = (await racha.Lia.GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;
        var close = await racha.Lia.PostAsync(racha.Path("/close"), null, Cancellation);
        // Mesmo com tudo pago, a comanda aberta segura o racha aberto
        await racha.Lia.PostAsJsonAsync(racha.Path("/payments"), new { from = aline, to = lia, amount = 2000 }, Cancellation);
        var home = await HomeAsync(racha);

        Assert.Equal(SettlementStatus.Open, settlement.Status);
        Assert.False(settlement.CanClose);
        Assert.Equal(HttpStatusCode.Conflict, close.StatusCode);
        Assert.Equal("A comanda está aberta: feche a conta, ou tire os pedidos, antes de encerrar o racha.", await ErrorOf(close));
        Assert.Equal((SettlementStatus.Open, 800L), (home.Status, home.OpenTab));
    }

    [Fact]
    public async Task Um_nome_num_pedido_nao_sai_do_racha_e_apagar_o_racha_leva_a_comanda()
    {
        await using var racha = await RachaAsync("nomepedido");
        var balde = await AddedAsync(racha, racha.Lia, "Balde", 4500, [racha.IdOf("Aline")]);

        var remove = await racha.Lia.DeleteAsync(racha.Path($"/members/{racha.IdOf("Aline")}"), Cancellation);
        var delete = await racha.Lia.DeleteAsync(racha.Path(), Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, remove.StatusCode);
        Assert.Equal("Esse nome está num pedido da comanda, então não pode sair da lista.", await ErrorOf(remove));
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.TabOrders.AnyAsync(o => o.Id == balde.Id, Cancellation));
    }

    [Fact]
    public async Task A_comanda_tem_ate_200_pedidos()
    {
        await using var racha = await RachaAsync("limitepedidos");
        var lia = racha.IdOf("Lia");
        await using (var db = database.CreateContext())
        {
            var now = racha.App.Time.GetUtcNow();
            db.TabOrders.AddRange(Enumerable.Range(0, TabOrder.MaxPerTab).Select(_ =>
            {
                var order = new TabOrder { Id = Guid.CreateVersion7(now), GroupId = racha.Group.Id, Amount = 100, CreatedAt = now, UpdatedAt = now };
                order.Consumers.Add(new TabOrderConsumer { OrderId = order.Id, MemberId = lia });
                return order;
            }));
            await db.SaveChangesAsync(Cancellation);
        }

        var response = await AddAsync(racha, racha.Lia, "Mais um", 100, [lia]);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("A comanda pode ter até 200 pedidos.", await ErrorOf(response));
    }

    [Fact]
    public async Task A_limpeza_apaga_de_vez_os_pedidos_que_nao_da_mais_para_desfazer()
    {
        await using var racha = await RachaAsync("limpapedidos");
        var lia = racha.IdOf("Lia");
        var old = await AddedAsync(racha, racha.Lia, "Balde", 4500, [lia]);
        await racha.Lia.DeleteAsync(racha.Path($"/tab/orders/{old.Id}?version={old.Version}"), Cancellation);
        racha.App.Time.Advance(ExpenseService.UndoWindow + TimeSpan.FromSeconds(1));
        var recent = await AddedAsync(racha, racha.Lia, "Água", 800, [lia]);
        await racha.Lia.DeleteAsync(racha.Path($"/tab/orders/{recent.Id}?version={recent.Version}"), Cancellation);

        await racha.App.Services.GetRequiredService<ExpiredRecordsCleanup>().RunOnceAsync(Cancellation);

        await using var db = database.CreateContext();
        Assert.False(await db.TabOrders.AnyAsync(o => o.Id == old.Id, Cancellation));
        Assert.True(await db.TabOrders.AnyAsync(o => o.Id == recent.Id, Cancellation));
    }
}
