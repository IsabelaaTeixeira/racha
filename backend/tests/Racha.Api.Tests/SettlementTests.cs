using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Racha.Api.Accounts;
using Racha.Api.Expenses;
using Racha.Api.Groups;
using Racha.Api.Security;
using Racha.Api.Settling;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>O acerto: as dívidas, marcar e apagar pagamentos, desfazer, simplificar e encerrar.</summary>
public sealed class SettlementTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly string[] AlineAndBruno = ["Aline", "Bruno"];

    // O relógio dos testes começa em 19/11/2026, ao meio-dia em UTC
    private const string Today = "2026-11-19";

    private static Uri Url(string path) => new(path, UriKind.Relative);

    /// <summary>
    /// Um racha da Lia (admin) com a Aline e o Bruno, só com o nome. A Bia entra pelo convite como
    /// pessoa nova (tem conta, não é admin). O Caio tem conta, mas não está no racha.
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

    /// <summary>Lança uma conta por igual entre as pessoas, paga por uma delas.</summary>
    private static async Task<ExpenseResponse> ExpenseAsync(TestRacha racha, long subtotal, Guid payer, Guid[] people, HttpClient? client = null)
    {
        var response = await (client ?? racha.Lia).PostAsJsonAsync(racha.Path("/expenses"), new
        {
            description = "Pizza",
            date = Today,
            subtotal,
            serviceFeeBasisPoints = 0,
            split = new { method = "equal", participants = people },
            payment = new { method = "single", payer },
        }, Cancellation);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ExpenseResponse>(Cancellation))!;
    }

    private static async Task<SettlementResponse> SettlementAsync(TestRacha racha, HttpClient? client = null) =>
        (await (client ?? racha.Lia).GetFromJsonAsync<SettlementResponse>(racha.Path("/settlement"), Cancellation))!;

    private static Task<HttpResponseMessage> PayAsync(TestRacha racha, HttpClient client, Guid from, Guid to, long amount) =>
        client.PostAsJsonAsync(racha.Path("/payments"), new { from, to, amount }, Cancellation);

    private static async Task<PaymentResponse> PaidAsync(TestRacha racha, HttpClient client, Guid from, Guid to, long amount)
    {
        var response = await PayAsync(racha, client, from, to, amount);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>(Cancellation))!;
    }

    private static async Task<List<HistoryEntryResponse>> HistoryAsync(TestRacha racha) =>
        (await racha.Lia.GetFromJsonAsync<List<HistoryEntryResponse>>(racha.Path("/history"), Cancellation))!;

    private static async Task<GroupSummaryResponse> HomeAsync(TestRacha racha, HttpClient client) =>
        (await client.GetFromJsonAsync<List<GroupSummaryResponse>>(Url("/api/groups"), Cancellation))!.Single(g => g.Id == racha.Group.Id);

    private static async Task<string> ErrorOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorResponse>(Cancellation))!.Error;

    [Fact]
    public async Task Cada_um_deve_a_quem_pagou_a_conta()
    {
        await using var racha = await RachaAsync("dividas");
        var (lia, aline, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        await ExpenseAsync(racha, 12000, lia, [lia, aline, bruno, bia]);

        var settlement = await SettlementAsync(racha);
        var byBia = await SettlementAsync(racha, racha.Bia);

        Assert.Equal(SettlementStatus.Open, settlement.Status);
        Assert.True(settlement.SimplifyDebts);
        Assert.Equal(9000, settlement.Pending);
        // A ordem da lista: Aline, Bia, Bruno (o valor empata)
        Assert.Equal([(aline, lia, 3000L), (bia, lia, 3000L), (bruno, lia, 3000L)], settlement.Debts.Select(d => (d.From, d.To, d.Amount)));
        Assert.All(settlement.Debts, d => Assert.False(d.Merged));
        // Quem recebe é a Lia: só ela marca
        Assert.All(settlement.Debts, d => Assert.True(d.CanMark));
        Assert.All(byBia.Debts, d => Assert.False(d.CanMark));
        var you = settlement.Balances.Single(b => b.MemberId == lia);
        Assert.Equal((12000L, 3000L, 0L, 0L, 9000L), (you.Paid, you.Consumed, you.Sent, you.Received, you.Balance));
        Assert.True(settlement.CanChangeSimplify);
        Assert.False(byBia.CanChangeSimplify);
        Assert.True(settlement.CanClose);
        Assert.False(byBia.CanClose);
    }

    [Fact]
    public async Task Quem_recebe_marca_o_pagamento_inteiro_ou_uma_parte()
    {
        await using var racha = await RachaAsync("marcar");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        await ExpenseAsync(racha, 9000, lia, [lia, aline, bia]);

        var partial = await PaidAsync(racha, racha.Lia, aline, lia, 1000);
        racha.App.Time.Advance(TimeSpan.FromSeconds(1));
        var full = await PaidAsync(racha, racha.Lia, bia, lia, 3000);
        var settlement = await SettlementAsync(racha);

        Assert.Equal((aline, lia, 1000L, (Guid?)lia), (partial.From, partial.To, partial.Amount, partial.RecordedById));
        Assert.True(partial.CanDelete);
        Assert.NotNull(partial.UndoUntil);
        Assert.Equal([(aline, lia, 2000L)], settlement.Debts.Select(d => (d.From, d.To, d.Amount)));
        Assert.Equal([full.Id, partial.Id], settlement.Payments.Select(p => p.Id));
        var you = settlement.Balances.Single(b => b.MemberId == lia);
        Assert.Equal((4000L, 2000L), (you.Received, you.Balance));
        Assert.Equal(2000, (await HomeAsync(racha, racha.Lia)).YourBalance);
        Assert.Equal(0, (await HomeAsync(racha, racha.Bia)).YourBalance);

        var entry = (await HistoryAsync(racha))[0];
        Assert.Equal(GroupEventTypes.PaymentRecorded, entry.Type);
        Assert.Equal("Bia", entry.Data.GetProperty("from").GetString());
        Assert.Equal("Lia", entry.Data.GetProperty("to").GetString());
        Assert.Equal(3000, entry.Data.GetProperty("amount").GetInt64());
    }

    [Fact]
    public async Task So_quem_recebe_marca_e_um_admin_marca_por_quem_nao_tem_conta()
    {
        await using var racha = await RachaAsync("quemmarca");
        var (lia, aline, bruno, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"), racha.IdOf("Bia"));
        // A Lia recebe da Bia; a Aline (sem conta) recebe do Bruno
        await ExpenseAsync(racha, 2000, lia, [lia, bia]);
        await ExpenseAsync(racha, 2000, aline, [aline, bruno]);

        var debtorMarks = await PayAsync(racha, racha.Bia, bia, lia, 1000);
        var memberMarksForAline = await PayAsync(racha, racha.Bia, bruno, aline, 1000);
        var adminMarksForAline = await PayAsync(racha, racha.Lia, bruno, aline, 1000);
        var outsider = await PayAsync(racha, racha.Caio, bia, lia, 1000);

        Assert.Equal(HttpStatusCode.Forbidden, debtorMarks.StatusCode);
        Assert.Equal("Só quem recebe marca como pago. Se quem recebe não tem conta, um admin marca.", await ErrorOf(debtorMarks));
        Assert.Equal(HttpStatusCode.Forbidden, memberMarksForAline.StatusCode);
        Assert.Equal(HttpStatusCode.Created, adminMarksForAline.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
        var debts = (await SettlementAsync(racha, racha.Bia)).Debts;
        Assert.Equal([(bia, lia, 1000L)], debts.Select(d => (d.From, d.To, d.Amount)));
    }

    [Fact]
    public async Task O_pagamento_vai_de_um_centavo_ate_o_que_a_pessoa_deve()
    {
        await using var racha = await RachaAsync("valor");
        var (lia, aline, bruno) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"));
        await ExpenseAsync(racha, 6000, lia, [lia, aline]);

        var tooMuch = await PayAsync(racha, racha.Lia, aline, lia, 3001);
        var zero = await PayAsync(racha, racha.Lia, aline, lia, 0);
        var noDebt = await PayAsync(racha, racha.Lia, bruno, lia, 100);
        var reverse = await PayAsync(racha, racha.Lia, lia, aline, 100);
        var same = await PayAsync(racha, racha.Lia, lia, lia, 100);
        var stranger = await PayAsync(racha, racha.Lia, Guid.NewGuid(), lia, 100);
        var missing = await racha.Lia.PostAsJsonAsync(racha.Path("/payments"), new { amount = 100 }, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        Assert.Equal("O pagamento não pode passar do que falta: R$ 30,00.", await ErrorOf(tooMuch));
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
        Assert.Equal("O valor precisa ser maior que zero.", await ErrorOf(zero));
        Assert.Equal(HttpStatusCode.Conflict, noDebt.StatusCode);
        Assert.Equal("Essa dívida não existe mais. Veja como ficou o acerto.", await ErrorOf(noDebt));
        // A Lia é quem recebe, então não deve nada à Aline (e a Aline não tem conta: a Lia marca como admin)
        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, stranger.StatusCode);
        Assert.Equal("Essa pessoa não está no racha.", await ErrorOf(stranger));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
    }

    [Fact]
    public async Task Duas_marcacoes_da_mesma_divida_ao_mesmo_tempo_nao_pagam_duas_vezes()
    {
        await using var racha = await RachaAsync("aomesmotempo");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        await ExpenseAsync(racha, 6000, lia, [lia, aline]);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PayAsync(racha, racha.Lia, aline, lia, 3000)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var settlement = await SettlementAsync(racha);
        Assert.Empty(settlement.Debts);
        Assert.Single(settlement.Payments);
    }

    [Fact]
    public async Task Desfazer_o_pagamento_marcado_traz_a_divida_de_volta()
    {
        await using var racha = await RachaAsync("desfazermarcar");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        await ExpenseAsync(racha, 6000, lia, [lia, aline]);
        var payment = await PaidAsync(racha, racha.Lia, aline, lia, 3000);

        var byOther = await racha.Bia.PostAsync(racha.Path($"/payments/{payment.Id}/undo"), null, Cancellation);
        var undone = await racha.Lia.PostAsync(racha.Path($"/payments/{payment.Id}/undo"), null, Cancellation);
        var again = await racha.Lia.PostAsync(racha.Path($"/payments/{payment.Id}/undo"), null, Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, byOther.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, undone.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        var settlement = await SettlementAsync(racha);
        Assert.Equal(3000, settlement.Pending);
        Assert.Empty(settlement.Payments);
        var entry = (await HistoryAsync(racha))[0];
        Assert.Equal(GroupEventTypes.PaymentUndone, entry.Type);
        Assert.Equal(UndoKinds.Added, entry.Data.GetProperty("undone").GetString());
    }

    [Fact]
    public async Task Um_pagamento_marcado_por_engano_se_apaga_e_o_apagar_tambem_se_desfaz()
    {
        await using var racha = await RachaAsync("apagar");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        await ExpenseAsync(racha, 9000, lia, [lia, aline, bia]);
        var payment = await PaidAsync(racha, racha.Lia, bia, lia, 3000);
        racha.App.Time.Advance(ExpenseService.UndoWindow + TimeSpan.FromSeconds(1));
        Assert.Null((await SettlementAsync(racha)).Payments.Single().UndoUntil);

        // A Bia pagou, mas quem apaga é quem recebeu
        var byDebtor = await racha.Bia.DeleteAsync(racha.Path($"/payments/{payment.Id}"), Cancellation);
        var deleted = await racha.Lia.DeleteAsync(racha.Path($"/payments/{payment.Id}"), Cancellation);
        var afterDelete = await SettlementAsync(racha);
        var entry = (await HistoryAsync(racha))[0];
        var restored = await racha.Lia.PostAsync(racha.Path($"/payments/{payment.Id}/undo"), null, Cancellation);
        var afterUndo = await SettlementAsync(racha);

        Assert.Equal(HttpStatusCode.Forbidden, byDebtor.StatusCode);
        Assert.Equal("Só quem recebeu apaga o pagamento. Se quem recebeu não tem conta, um admin apaga.", await ErrorOf(byDebtor));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Empty(afterDelete.Payments);
        Assert.Equal(6000, afterDelete.Pending);
        Assert.Equal(GroupEventTypes.PaymentDeleted, entry.Type);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.Equal(payment.Id, Assert.Single(afterUndo.Payments).Id);
        Assert.Equal(3000, afterUndo.Pending);
    }

    [Fact]
    public async Task Desfazer_tem_prazo_e_nao_paga_duas_vezes()
    {
        await using var racha = await RachaAsync("prazo");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        await ExpenseAsync(racha, 6000, lia, [lia, aline]);
        var first = await PaidAsync(racha, racha.Lia, aline, lia, 3000);
        await racha.Lia.DeleteAsync(racha.Path($"/payments/{first.Id}"), Cancellation);
        // A Lia marcou de novo depois de apagar: desfazer o apagar pagaria a dívida duas vezes
        await PaidAsync(racha, racha.Lia, aline, lia, 3000);

        var twice = await racha.Lia.PostAsync(racha.Path($"/payments/{first.Id}/undo"), null, Cancellation);
        racha.App.Time.Advance(ExpenseService.UndoWindow + TimeSpan.FromSeconds(1));
        var late = await racha.Lia.PostAsync(racha.Path($"/payments/{first.Id}/undo"), null, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal("Não dá pra desfazer: a dívida mudou desde que o pagamento foi apagado.", await ErrorOf(twice));
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("Não dá mais pra desfazer.", await ErrorOf(late));
        Assert.Single((await SettlementAsync(racha)).Payments);
    }

    [Fact]
    public async Task Se_a_conta_muda_depois_do_pagamento_quem_recebeu_a_mais_devolve()
    {
        await using var racha = await RachaAsync("devolve");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        var expense = await ExpenseAsync(racha, 6000, lia, [lia, aline]);
        await PaidAsync(racha, racha.Lia, aline, lia, 3000);

        // A conta era de R$ 40,00: a Aline pagou R$ 10,00 a mais
        var edited = await racha.Lia.PutAsJsonAsync(racha.Path($"/expenses/{expense.Id}"), new
        {
            description = "Pizza",
            date = Today,
            subtotal = 4000,
            serviceFeeBasisPoints = 0,
            split = new { method = "equal", participants = new[] { lia, aline } },
            payment = new { method = "single", payer = lia },
            version = expense.Version,
        }, Cancellation);
        var settlement = await SettlementAsync(racha);

        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal([(lia, aline, 1000L)], settlement.Debts.Select(d => (d.From, d.To, d.Amount)));
    }

    [Fact]
    public async Task So_admin_liga_e_desliga_a_simplificacao()
    {
        await using var racha = await RachaAsync("simplificar");
        var (lia, aline, bruno) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bruno"));
        // A Lia pagou por ela, Aline e Bruno; a Aline pagou por ela e Bruno. A Aline fica quite, e, com a
        // simplificação, o Bruno paga tudo à Lia numa transferência só
        await ExpenseAsync(racha, 9000, lia, [lia, aline, bruno]);
        await ExpenseAsync(racha, 6000, aline, [aline, bruno]);

        var simplified = await SettlementAsync(racha);
        var byMember = await racha.Bia.PatchAsJsonAsync(racha.Path("/settings"), new { simplifyDebts = false }, Cancellation);
        var turnedOff = await racha.Lia.PatchAsJsonAsync(racha.Path("/settings"), new { simplifyDebts = false }, Cancellation);
        var direct = await SettlementAsync(racha);
        var entry = (await HistoryAsync(racha))[0];
        var missing = await racha.Lia.PatchAsJsonAsync(racha.Path("/settings"), new { }, Cancellation);

        Assert.Equal([(bruno, lia, 6000L, true)], simplified.Debts.Select(d => (d.From, d.To, d.Amount, d.Merged)));
        Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, turnedOff.StatusCode);
        Assert.False(direct.SimplifyDebts);
        // Sem simplificar, a ordem da lista desempata: Aline, Bia, Bruno, Lia
        Assert.Equal([(aline, lia, 3000L), (bruno, aline, 3000L), (bruno, lia, 3000L)], direct.Debts.Select(d => (d.From, d.To, d.Amount)));
        Assert.All(direct.Debts, d => Assert.False(d.Merged));
        Assert.Equal(GroupEventTypes.SimplifyChanged, entry.Type);
        Assert.False(entry.Data.GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
    }

    [Fact]
    public async Task O_racha_rapido_se_encerra_sozinho_quando_tudo_e_pago()
    {
        await using var racha = await RachaAsync("fechado");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        Assert.Equal(SettlementStatus.Open, (await SettlementAsync(racha)).Status);
        await ExpenseAsync(racha, 9000, lia, [lia, aline, bia]);
        await PaidAsync(racha, racha.Lia, aline, lia, 3000);
        await PaidAsync(racha, racha.Lia, bia, lia, 3000);

        var settlement = await SettlementAsync(racha);
        var home = await HomeAsync(racha, racha.Bia);
        // Lançar outra conta reabre
        await ExpenseAsync(racha, 1000, bia, [lia, bia], racha.Bia);
        var reopened = await SettlementAsync(racha);

        Assert.Equal(SettlementStatus.Settled, settlement.Status);
        Assert.False(settlement.CanClose);
        Assert.Equal(SettlementStatus.Settled, home.Status);
        Assert.Equal(SettlementStatus.Open, reopened.Status);
    }

    [Fact]
    public async Task Um_admin_encerra_o_racha_rapido_com_pendencia_e_lancar_outra_conta_reabre()
    {
        await using var racha = await RachaAsync("pendencia");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        var nothingYet = await racha.Lia.PostAsync(racha.Path("/close"), null, Cancellation);
        await ExpenseAsync(racha, 9000, lia, [lia, aline, bia]);

        var byMember = await racha.Bia.PostAsync(racha.Path("/close"), null, Cancellation);
        var closed = await racha.Lia.PostAsync(racha.Path("/close"), null, Cancellation);
        var settlement = await SettlementAsync(racha);
        var home = await HomeAsync(racha, racha.Lia);
        var entry = (await HistoryAsync(racha))[0];
        // Encerrado, ainda aceita pagamento
        await PaidAsync(racha, racha.Lia, aline, lia, 3000);
        await ExpenseAsync(racha, 1000, bia, [lia, bia], racha.Bia);
        var reopened = await SettlementAsync(racha);

        Assert.Equal(HttpStatusCode.Conflict, nothingYet.StatusCode);
        Assert.Equal("Lance uma conta antes de encerrar o racha.", await ErrorOf(nothingYet));
        Assert.Equal(HttpStatusCode.Forbidden, byMember.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        Assert.Equal(SettlementStatus.ClosedWithPending, settlement.Status);
        Assert.NotNull(settlement.ClosedAt);
        Assert.False(settlement.CanClose);
        Assert.Equal(SettlementStatus.ClosedWithPending, home.Status);
        Assert.Equal(GroupEventTypes.Closed, entry.Type);
        Assert.Equal(6000, entry.Data.GetProperty("pending").GetInt64());
        Assert.Equal(SettlementStatus.Open, reopened.Status);
        Assert.Null(reopened.ClosedAt);
    }

    [Fact]
    public async Task So_o_racha_rapido_com_divida_se_encerra()
    {
        await using var fixo = await RachaAsync("fixoencerra", kind: "ongoing");
        var lia = fixo.IdOf("Lia");
        await ExpenseAsync(fixo, 2000, lia, [lia, fixo.IdOf("Aline")]);
        await using var pago = await RachaAsync("pagoencerra");
        await ExpenseAsync(pago, 2000, pago.IdOf("Lia"), [pago.IdOf("Lia")]);

        var ongoing = await fixo.Lia.PostAsync(fixo.Path("/close"), null, Cancellation);
        var settled = await pago.Lia.PostAsync(pago.Path("/close"), null, Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, ongoing.StatusCode);
        Assert.Equal("Só o racha rápido se encerra. O racha fixo fica aberto.", await ErrorOf(ongoing));
        Assert.Equal(SettlementStatus.Open, (await SettlementAsync(fixo)).Status);
        Assert.False((await SettlementAsync(fixo)).CanClose);
        Assert.Equal(HttpStatusCode.Conflict, settled.StatusCode);
        Assert.Equal("Esse racha já está fechado: tudo pago.", await ErrorOf(settled));
    }

    [Fact]
    public async Task O_racha_so_pode_ser_apagado_quando_ninguem_deve_nada()
    {
        await using var racha = await RachaAsync("apagaracha");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        await ExpenseAsync(racha, 6000, lia, [lia, aline]);

        var blocked = await racha.Lia.DeleteAsync(racha.Path(), Cancellation);
        var payment = await PaidAsync(racha, racha.Lia, aline, lia, 3000);
        var deleted = await racha.Lia.DeleteAsync(racha.Path(), Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("Ainda tem gente devendo nesse racha. Dá pra apagar quando tudo estiver pago.", await ErrorOf(blocked));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.Payments.AnyAsync(p => p.Id == payment.Id, Cancellation));
        Assert.False(await db.Groups.AnyAsync(g => g.Id == racha.Group.Id, Cancellation));
    }

    [Fact]
    public async Task Um_nome_que_esta_num_pagamento_nao_sai_do_racha()
    {
        await using var racha = await RachaAsync("nomepago");
        var (lia, bruno) = (racha.IdOf("Lia"), racha.IdOf("Bruno"));
        var expense = await ExpenseAsync(racha, 2000, lia, [lia, bruno]);
        var payment = await PaidAsync(racha, racha.Lia, bruno, lia, 1000);
        await racha.Lia.DeleteAsync(racha.Path($"/expenses/{expense.Id}?version={expense.Version}"), Cancellation);

        var blocked = await racha.Lia.DeleteAsync(racha.Path($"/members/{bruno}"), Cancellation);
        await racha.Lia.DeleteAsync(racha.Path($"/payments/{payment.Id}"), Cancellation);
        var removed = await racha.Lia.DeleteAsync(racha.Path($"/members/{bruno}"), Cancellation);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("Esse nome está em pagamentos do racha, então não pode sair da lista.", await ErrorOf(blocked));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task A_limpeza_apaga_de_vez_os_pagamentos_que_nao_da_mais_para_desfazer()
    {
        await using var racha = await RachaAsync("limpapaga");
        var (lia, aline, bia) = (racha.IdOf("Lia"), racha.IdOf("Aline"), racha.IdOf("Bia"));
        await ExpenseAsync(racha, 9000, lia, [lia, aline, bia]);
        var old = await PaidAsync(racha, racha.Lia, aline, lia, 3000);
        await racha.Lia.DeleteAsync(racha.Path($"/payments/{old.Id}"), Cancellation);
        racha.App.Time.Advance(ExpenseService.UndoWindow + TimeSpan.FromSeconds(1));
        var recent = await PaidAsync(racha, racha.Lia, bia, lia, 3000);
        await racha.Lia.DeleteAsync(racha.Path($"/payments/{recent.Id}"), Cancellation);

        await racha.App.Services.GetRequiredService<ExpiredRecordsCleanup>().RunOnceAsync(Cancellation);

        await using var db = database.CreateContext();
        Assert.False(await db.Payments.AnyAsync(p => p.Id == old.Id, Cancellation));
        Assert.True(await db.Payments.AnyAsync(p => p.Id == recent.Id, Cancellation));
    }

    [Fact]
    public async Task Quem_nao_esta_no_racha_nao_ve_nem_mexe_no_acerto()
    {
        await using var racha = await RachaAsync("acertoalheio");
        var (lia, aline) = (racha.IdOf("Lia"), racha.IdOf("Aline"));
        await ExpenseAsync(racha, 6000, lia, [lia, aline]);
        var payment = await PaidAsync(racha, racha.Lia, aline, lia, 1000);

        HttpResponseMessage[] responses =
        [
            await racha.Caio.GetAsync(racha.Path("/settlement"), Cancellation),
            await racha.Caio.DeleteAsync(racha.Path($"/payments/{payment.Id}"), Cancellation),
            await racha.Caio.PostAsync(racha.Path($"/payments/{payment.Id}/undo"), null, Cancellation),
            await racha.Caio.PatchAsJsonAsync(racha.Path("/settings"), new { simplifyDebts = false }, Cancellation),
            await racha.Caio.PostAsync(racha.Path("/close"), null, Cancellation),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Single((await SettlementAsync(racha)).Payments);
    }

    [Fact]
    public async Task O_acerto_e_o_historico_nao_trazem_o_e_mail_de_ninguem()
    {
        await using var racha = await RachaAsync("acertoprivado");
        var (lia, bia) = (racha.IdOf("Lia"), racha.IdOf("Bia"));
        await ExpenseAsync(racha, 6000, lia, [lia, bia]);
        await PaidAsync(racha, racha.Lia, bia, lia, 3000);

        var settlement = await racha.Bia.GetStringAsync(racha.Path("/settlement"), Cancellation);
        var history = JsonSerializer.Serialize(await HistoryAsync(racha));

        Assert.DoesNotContain("@exemplo.com", settlement, StringComparison.Ordinal);
        Assert.DoesNotContain("@exemplo.com", history, StringComparison.Ordinal);
    }
}
