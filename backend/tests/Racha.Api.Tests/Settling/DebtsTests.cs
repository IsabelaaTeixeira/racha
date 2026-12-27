using Racha.Api.Groups;
using Racha.Api.Settling;

namespace Racha.Api.Tests.Settling;

/// <summary>Quem paga para quem: casos escolhidos, com e sem simplificação.</summary>
public sealed class DebtsTests
{
    private static readonly Guid Lia = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Aline = new("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid Bruno = new("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid Carla = new("00000000-0000-0000-0000-00000000000d");

    // A ordem da lista do racha (desempata as dívidas de mesmo valor)
    private static readonly Guid[] Order = [Aline, Bruno, Carla, Lia];

    private static Dictionary<Guid, long> Balances(params (Guid Person, long Balance)[] people) => people.ToDictionary(p => p.Person, p => p.Balance);

    [Fact]
    public void Quem_pagou_a_conta_recebe_de_cada_um()
    {
        // A Lia pagou R$ 90,00 de uma conta dividida por três
        var transfers = Debts.Simplify(Balances((Lia, 6000), (Aline, -3000), (Bruno, -3000)), Order);

        Assert.Equal([new Transfer(Aline, Lia, 3000), new Transfer(Bruno, Lia, 3000)], transfers);
    }

    [Fact]
    public void A_simplificacao_junta_as_dividas_e_diz_quais_juntou()
    {
        // A Aline pagou R$ 90,00 (Aline, Bruno e Carla); o Bruno pagou R$ 60,00 (Bruno e Carla).
        // Direto, o Bruno deve 30 à Aline, e a Carla deve 30 à Aline e 30 ao Bruno. O Bruno fica
        // quite, e a simplificação manda a Carla pagar 60 à Aline, numa transferência só.
        IReadOnlyDictionary<Guid, long>[] expenses =
        [
            Balances((Aline, 6000), (Bruno, -3000), (Carla, -3000)),
            Balances((Bruno, 3000), (Carla, -3000)),
        ];
        var balances = Balances((Aline, 6000), (Bruno, 0), (Carla, -6000));

        var direct = Debts.Direct(expenses, [], Order);
        var simplified = Debts.Of(simplify: true, balances, expenses, [], Order);
        var withoutSimplifying = Debts.Of(simplify: false, balances, expenses, [], Order);

        Assert.Equal([new Transfer(Bruno, Aline, 3000), new Transfer(Carla, Aline, 3000), new Transfer(Carla, Bruno, 3000)], direct);
        Assert.Equal([new Debt(Carla, Aline, 6000, Merged: true)], simplified);
        Assert.Equal(direct.Select(t => new Debt(t.From, t.To, t.Amount, Merged: false)), withoutSimplifying);
    }

    [Fact]
    public void Uma_divida_que_a_simplificacao_nao_mudou_nao_e_juntada()
    {
        IReadOnlyDictionary<Guid, long>[] expenses = [Balances((Lia, 6000), (Aline, -3000), (Bruno, -3000))];

        var debts = Debts.Of(simplify: true, expenses[0], expenses, [], Order);

        Assert.All(debts, d => Assert.False(d.Merged));
    }

    [Fact]
    public void Dividas_entre_as_mesmas_duas_pessoas_se_compensam()
    {
        // A Aline deve 30 ao Bruno numa conta, e o Bruno deve 10 à Aline em outra
        IReadOnlyDictionary<Guid, long>[] expenses = [Balances((Bruno, 3000), (Aline, -3000)), Balances((Aline, 1000), (Bruno, -1000))];

        Assert.Equal([new Transfer(Aline, Bruno, 2000)], Debts.Direct(expenses, [], Order));
    }

    [Fact]
    public void Sem_simplificacao_uma_roda_de_dividas_continua_de_pe()
    {
        // A Aline pagou pelo Bruno, o Bruno pela Carla e a Carla pela Aline: no saldo, ninguém deve
        // nada, mas, sem simplificar, cada uma paga a quem pagou por ela
        IReadOnlyDictionary<Guid, long>[] expenses =
        [
            Balances((Aline, 1000), (Bruno, -1000)),
            Balances((Bruno, 1000), (Carla, -1000)),
            Balances((Carla, 1000), (Aline, -1000)),
        ];
        var balances = Balances((Aline, 0), (Bruno, 0), (Carla, 0));

        Assert.Empty(Debts.Of(simplify: true, balances, expenses, [], Order));
        Assert.Equal(3, Debts.Of(simplify: false, balances, expenses, [], Order).Count);
    }

    [Fact]
    public void Um_pagamento_abate_a_divida_e_o_que_passa_dela_volta_ao_contrario()
    {
        IReadOnlyDictionary<Guid, long>[] expenses = [Balances((Lia, 3000), (Aline, -3000))];

        var partial = Debts.Direct(expenses, [new Transfer(Aline, Lia, 1000)], Order);
        // A conta mudou depois que a Aline pagou 50: agora é a Lia que devolve 20
        var over = Debts.Direct(expenses, [new Transfer(Aline, Lia, 5000)], Order);
        var paid = Debts.Direct(expenses, [new Transfer(Aline, Lia, 3000)], Order);

        Assert.Equal([new Transfer(Aline, Lia, 2000)], partial);
        Assert.Equal([new Transfer(Lia, Aline, 2000)], over);
        Assert.Empty(paid);
    }

    [Fact]
    public void Quem_deve_mais_paga_primeiro_a_quem_tem_mais_a_receber_e_o_empate_vai_pela_lista()
    {
        var transfers = Debts.Simplify(Balances((Lia, 5000), (Carla, 1000), (Bruno, -3000), (Aline, -3000)), Order);

        // Aline e Bruno devem o mesmo: a Aline vem antes na lista
        Assert.Equal([new Transfer(Aline, Lia, 3000), new Transfer(Bruno, Lia, 2000), new Transfer(Bruno, Carla, 1000)], transfers);
    }

    [Fact]
    public void No_empate_quem_paga_vai_primeiro_para_quem_ja_devia_direto()
    {
        // A Lia pagou pelo Bruno e a Aline pagou pela Carla, o mesmo valor. Só pela ordem da lista, o
        // Bruno pagaria à Aline, e a Carla à Lia: duas dívidas juntadas sem precisar
        IReadOnlyDictionary<Guid, long>[] expenses = [Balances((Lia, 1000), (Bruno, -1000)), Balances((Aline, 1000), (Carla, -1000))];
        var balances = Balances((Lia, 1000), (Bruno, -1000), (Aline, 1000), (Carla, -1000));

        var debts = Debts.Of(simplify: true, balances, expenses, [], Order);

        Assert.Equal([new Debt(Bruno, Lia, 1000, Merged: false), new Debt(Carla, Aline, 1000, Merged: false)], debts);
        Assert.Equal([new Transfer(Bruno, Aline, 1000), new Transfer(Carla, Lia, 1000)], Debts.Simplify(balances, Order));
    }

    [Fact]
    public void Os_saldos_precisam_somar_zero()
    {
        Assert.Throws<ArgumentException>(() => Debts.Simplify(Balances((Lia, 100), (Aline, -99)), Order));
    }

    [Fact]
    public void O_acerto_soma_as_contas_e_os_pagamentos_de_cada_pessoa()
    {
        var pizza = Guid.NewGuid();
        ShareRow[] shares = [new(pizza, Lia, 9000, 3000), new(pizza, Aline, 0, 3000), new(pizza, Bruno, 0, 3000)];

        var settlement = Settlement.Compute(simplify: true, Order, shares, [new Transfer(Aline, Lia, 1000)]);

        var byId = settlement.Balances.ToDictionary(b => b.MemberId);
        Assert.Equal(new MemberBalance(Lia, 9000, 3000, 0, 1000), byId[Lia]);
        Assert.Equal(5000, byId[Lia].Balance);
        Assert.Equal(-2000, byId[Aline].Balance);
        Assert.Equal(0, byId[Carla].Balance);
        Assert.Equal(Order, settlement.Balances.Select(b => b.MemberId));
        Assert.Equal(5000, settlement.Pending);
        Assert.Equal(2000, settlement.DebtBetween(Aline, Lia));
        Assert.Equal(0, settlement.DebtBetween(Lia, Aline));
    }

    [Fact]
    public void O_racha_rapido_se_encerra_com_tudo_pago_e_o_fixo_nunca()
    {
        var pizza = Guid.NewGuid();
        ShareRow[] shares = [new(pizza, Lia, 2000, 1000), new(pizza, Aline, 0, 1000)];
        var open = Settlement.Compute(simplify: true, Order, shares, []);
        var paid = Settlement.Compute(simplify: true, Order, shares, [new Transfer(Aline, Lia, 1000)]);
        var empty = Settlement.Compute(simplify: true, Order, [], []);
        var closedAt = DateTimeOffset.UnixEpoch;

        Assert.Equal(SettlementStatus.Open, open.StatusOf(GroupKind.Quick, null));
        Assert.Equal(SettlementStatus.ClosedWithPending, open.StatusOf(GroupKind.Quick, closedAt));
        Assert.Equal(SettlementStatus.Settled, paid.StatusOf(GroupKind.Quick, null));
        Assert.Equal(SettlementStatus.Settled, paid.StatusOf(GroupKind.Quick, closedAt));
        Assert.Equal(SettlementStatus.Open, empty.StatusOf(GroupKind.Quick, null));
        Assert.Equal(SettlementStatus.Open, paid.StatusOf(GroupKind.Ongoing, null));
    }
}
