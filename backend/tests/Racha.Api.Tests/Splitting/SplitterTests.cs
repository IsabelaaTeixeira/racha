using Racha.Api.Splitting;

namespace Racha.Api.Tests.Splitting;

/// <summary>
/// O motor de cálculo com casos conhecidos: as histórias do protótipo aprovado (os mesmos
/// valores que apareciam nas telas) e cada motivo de uma conta não fechar.
/// </summary>
public sealed class SplitterTests
{
    // As pessoas do Bar do Zé, na ordem fixa dos centavos (você lançou a conta)
    private static readonly Guid You = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Aline = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid Carla = Guid.Parse("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid Diego = Guid.Parse("00000000-0000-0000-0000-00000000000d");
    private static readonly Guid[] Table = [You, Aline, Carla, Diego];

    private static SplitResult Ok(Expense expense)
    {
        var outcome = Splitter.Calculate(expense);
        Assert.True(outcome.Succeeded, outcome.Error?.Message);
        return outcome.Result!;
    }

    private static SplitError Error(Expense expense)
    {
        var outcome = Splitter.Calculate(expense);
        Assert.False(outcome.Succeeded);
        return outcome.Error!;
    }

    private static long TotalOf(SplitResult result, Guid person) => result.Shares.Single(s => s.Person == person).Total;

    // A comanda do Bar do Zé no protótipo: soma R$ 196,00
    private static readonly Item[] BarItems =
    [
        new("Balde de cerveja", 9600, [You, Carla, Diego]),
        new("Porção de batata", 4000, [You, Carla, Diego]),
        new("2 refrigerantes", 1600, [Aline]),
        new("Caipirinha", 2400, [Carla]),
        new("Isca de frango", 2000, [You, Diego]),
    ];

    [Fact]
    public void Bar_do_Ze_por_itens_com_a_taxa_de_10_por_cento()
    {
        var result = Ok(new Expense(19600, 1000, Table, new ItemsSplit(BarItems), new SinglePayer(You)));

        Assert.Equal(1960, result.Fee);
        Assert.Equal(21560, result.Total);
        // A porção (R$ 40,00 para 3) dá R$ 13,34 para você (o centavo a mais) e R$ 13,33 para os outros
        Assert.Equal(5534, result.Shares[0].Consumption);
        // Com a taxa, as partes exatas são R$ 60,866..., R$ 17,60, R$ 76,266... e R$ 60,866...: os 2
        // centavos que sobram vão um para você e um para a Carla
        Assert.Equal(6087, TotalOf(result, You));
        Assert.Equal(1760, TotalOf(result, Aline));
        Assert.Equal(7627, TotalOf(result, Carla));
        Assert.Equal(6086, TotalOf(result, Diego));
        Assert.Equal(21560, result.Shares[0].Paid);
    }

    [Fact]
    public void Bar_do_Ze_no_modo_misto_a_Aline_paga_so_o_que_consumiu()
    {
        // As telas do protótipo: "Você pagou R$ 215,60", a Aline R$ 17,60 e cada um dos outros R$ 66,00
        var mixed = new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>> { [Aline] = [1600] }, [You, Carla, Diego]);
        var result = Ok(new Expense(19600, 1000, Table, mixed, new SinglePayer(You)));

        Assert.Equal(21560, result.Total);
        Assert.Equal(1760, TotalOf(result, Aline));
        Guid[] others = [You, Carla, Diego];
        Assert.All(others, p => Assert.Equal(6600, TotalOf(result, p)));
    }

    [Fact]
    public void Bar_do_Ze_por_igual_fecha_em_169_40_com_a_taxa()
    {
        var result = Ok(new Expense(15400, 1000, Table, new EqualSplit(Table), new SinglePayer(You)));

        Assert.Equal(1540, result.Fee);
        Assert.Equal(16940, result.Total);
        Assert.All(result.Shares, s => Assert.Equal(4235, s.Total));
    }

    [Fact]
    public void No_modo_misto_sem_ninguem_marcado_todo_mundo_divide_por_igual()
    {
        var result = Ok(new Expense(10000, 0, Table, new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>>(), Table), new SinglePayer(You)));

        Assert.All(result.Shares, s => Assert.Equal(2500, s.Total));
    }

    [Fact]
    public void No_modo_misto_quem_so_pagou_nao_entra_na_divisao()
    {
        // O Diego passou o cartão, mas não estava na mesa
        var mixed = new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>> { [Aline] = [1600] }, [You, Carla]);
        var result = Ok(new Expense(10000, 0, Table, mixed, new SinglePayer(Diego)));

        Assert.Equal([4200L, 1600L, 4200L, 0L], result.Shares.Select(s => s.Total));
        Assert.Equal(10000, result.Shares.Single(s => s.Person == Diego).Paid);
    }

    [Fact]
    public void Viagem_e_casa_por_igual()
    {
        var trip = Enumerable.Range(1, 6).Select(i => Guid.Parse($"00000000-0000-0000-0000-{i:000000000000}")).ToArray();
        var pousada = Ok(new Expense(120000, 0, trip, new EqualSplit(trip), new SinglePayer(trip[1])));
        var mercado = Ok(new Expense(13860, 0, trip, new EqualSplit(trip), new SinglePayer(trip[0])));
        var house = trip[..3];
        var aluguel = Ok(new Expense(300000, 0, house, new EqualSplit(house), new SinglePayer(house[0])));

        Assert.All(pousada.Shares, s => Assert.Equal(20000, s.Total));
        Assert.All(mercado.Shares, s => Assert.Equal(2310, s.Total));
        Assert.All(aluguel.Shares, s => Assert.Equal(100000, s.Total));
    }

    [Fact]
    public void Centavos_que_sobram_vao_um_a_um_na_ordem_fixa_e_aparecem()
    {
        var result = Ok(new Expense(10000, 0, [You, Aline, Carla], new EqualSplit([You, Aline, Carla]), new SinglePayer(You)));

        Assert.Equal([3334L, 3333L, 3333L], result.Shares.Select(s => s.Total));
        Assert.Equal([1, 0, 0], result.Shares.Select(s => s.ExtraCents));

        // Com a taxa, sobram centavos no consumo e de novo na taxa. R$ 109,98 para 4 dá R$ 27,495:
        // ninguém fica com os dois e paga R$ 27,51
        var withFee = Ok(new Expense(9998, 1000, Table, new EqualSplit(Table), new SinglePayer(You)));

        Assert.Equal([2750L, 2750L, 2749L, 2749L], withFee.Shares.Select(s => s.Total));
        Assert.Equal([1, 1, 0, 0], withFee.Shares.Select(s => s.ExtraCents));
    }

    [Fact]
    public void Quem_tem_a_parte_exata_nao_recebe_o_centavo_que_sobra()
    {
        // 2 centavos com pesos 2, 1 e 1: as partes exatas são 1; 0,5 e 0,5. O centavo que sobra
        // vai para a segunda pessoa (a primeira com fração), e não para a primeira da lista, que
        // pagaria o dobro do justo
        var extra = new int[3];

        Assert.Equal([1L, 1L, 0L], Splitter.Distribute(2, [2, 1, 1], extra));
        Assert.Equal([0, 1, 0], extra);
    }

    [Fact]
    public void Por_igual_so_entre_algumas_pessoas()
    {
        var result = Ok(new Expense(9000, 0, Table, new EqualSplit([Aline, Diego]), new SinglePayer(You)));

        Assert.Equal([0L, 4500L, 0L, 4500L], result.Shares.Select(s => s.Total));
    }

    [Fact]
    public void Por_partes_um_casal_conta_como_dois()
    {
        var parts = new SharesSplit(new Dictionary<Guid, int> { [You] = 2, [Aline] = 1 });
        var result = Ok(new Expense(30000, 0, [You, Aline], parts, new SinglePayer(You)));

        Assert.Equal([20000L, 10000L], result.Shares.Select(s => s.Total));
    }

    [Fact]
    public void Por_porcentagem()
    {
        var percentages = new PercentagesSplit(new Dictionary<Guid, int> { [You] = 3333, [Aline] = 3333, [Carla] = 3334 });
        var result = Ok(new Expense(10000, 0, [You, Aline, Carla], percentages, new SinglePayer(You)));

        Assert.Equal([3333L, 3333L, 3334L], result.Shares.Select(s => s.Total));
    }

    [Fact]
    public void Por_valores_exatos_com_a_taxa_proporcional()
    {
        var amounts = new AmountsSplit(new Dictionary<Guid, long> { [You] = 7000, [Aline] = 3000 });
        var result = Ok(new Expense(10000, 1000, [You, Aline], amounts, new SinglePayer(Aline)));

        Assert.Equal([7700L, 3300L], result.Shares.Select(s => s.Total));
        Assert.Equal([0L, 11000L], result.Shares.Select(s => s.Paid));
    }

    [Fact]
    public void A_taxa_arredonda_para_o_centavo_mais_proximo()
    {
        // 10% de R$ 12,35 = R$ 1,235, que vira R$ 1,24; 10% de R$ 12,34 = R$ 1,234, que vira R$ 1,23
        Assert.Equal(124, Ok(new Expense(1235, 1000, [You], new EqualSplit([You]), new SinglePayer(You))).Fee);
        Assert.Equal(123, Ok(new Expense(1234, 1000, [You], new EqualSplit([You]), new SinglePayer(You))).Fee);
        Assert.Equal(0, Ok(new Expense(1234, 0, [You], new EqualSplit([You]), new SinglePayer(You))).Fee);
    }

    [Fact]
    public void Varias_pessoas_pagaram_e_cada_um_pagou_a_sua_parte()
    {
        var several = new SeveralPayers(new Dictionary<Guid, long> { [You] = 6000, [Aline] = 4000 });
        var paid = Ok(new Expense(10000, 0, [You, Aline], new EqualSplit([You, Aline]), several));
        var own = Ok(new Expense(10000, 0, [You, Aline], new EqualSplit([You, Aline]), new EachPaidOwnShare()));

        Assert.Equal([6000L, 4000L], paid.Shares.Select(s => s.Paid));
        Assert.All(own.Shares, s => Assert.Equal(s.Total, s.Paid));
    }

    private static readonly Guid[] Crowd = [.. Enumerable.Range(1, Splitter.MaxPeople + 1).Select(i => Guid.Parse($"00000000-0000-0000-0001-{i:000000000000}"))];

    public static TheoryData<Expense, SplitErrorKind, string> Errors => new()
    {
        { new(10000, 0, [], new EqualSplit([You]), new SinglePayer(You)), SplitErrorKind.NoPeople, "A conta precisa de pelo menos uma pessoa." },
        { new(10000, 0, Crowd, new EqualSplit(Crowd), new SinglePayer(Crowd[0])), SplitErrorKind.TooManyPeople, "A conta pode ter até 50 pessoas." },
        { new(10000, 0, Table, new PercentagesSplit(new Dictionary<Guid, int> { [You] = 10001 }), new SinglePayer(You)), SplitErrorKind.PercentageOutOfRange, "Cada porcentagem vai de 0% a 100%." },
        { new(10000, 0, Table, new AmountsSplit(new Dictionary<Guid, long> { [You] = -1 }), new SinglePayer(You)), SplitErrorKind.AmountNegative, "Cada valor vai de R$ 0,00 até o valor da conta." },
        { new(20100, 0, Table, new ItemsSplit([.. Enumerable.Range(1, 201).Select(k => new Item($"Item {k}", 100, [You]))]), new SinglePayer(You)), SplitErrorKind.TooManyItems, "A conta pode ter até 200 itens." },
        { new(10000, 0, Table, new EqualSplit(Table), new SeveralPayers(new Dictionary<Guid, long> { [You] = -1 })), SplitErrorKind.PaymentNegative, "Cada valor pago vai de R$ 0,00 até o total da conta." },
        { new(0, 0, Table, new EqualSplit(Table), new SinglePayer(You)), SplitErrorKind.SubtotalMissing, "Digite quanto deu a conta." },
        { new(100_000_001, 0, Table, new EqualSplit(Table), new SinglePayer(You)), SplitErrorKind.SubtotalTooLarge, "A conta pode ter até R$ 1.000.000,00." },
        { new(10000, 3001, Table, new EqualSplit(Table), new SinglePayer(You)), SplitErrorKind.FeeOutOfRange, "A taxa de serviço vai de 0% a 30%." },
        { new(10000, 0, [You, You], new EqualSplit([You]), new SinglePayer(You)), SplitErrorKind.UnknownPerson, "A mesma pessoa aparece duas vezes na conta." },
        { new(10000, 0, [You], new EqualSplit([Aline]), new SinglePayer(You)), SplitErrorKind.UnknownPerson, "Essa pessoa não está na conta." },
        { new(10000, 0, Table, new EqualSplit([]), new SinglePayer(You)), SplitErrorKind.NoParticipants, "Escolha quem entra na divisão." },
        { new(10000, 0, Table, new SharesSplit(new Dictionary<Guid, int> { [You] = 100 }), new SinglePayer(You)), SplitErrorKind.PartsOutOfRange, "As partes vão de 0 a 99." },
        { new(10000, 0, Table, new SharesSplit(new Dictionary<Guid, int> { [You] = 0 }), new SinglePayer(You)), SplitErrorKind.NoParts, "Coloque pelo menos uma parte." },
        { new(10000, 0, Table, new PercentagesSplit(new Dictionary<Guid, int> { [You] = 5000, [Aline] = 4050 }), new SinglePayer(You)), SplitErrorKind.PercentagesDoNotAddUp, "As porcentagens somam 90,5%. Precisam somar 100%." },
        { new(10000, 0, Table, new AmountsSplit(new Dictionary<Guid, long> { [You] = 9700 }), new SinglePayer(You)), SplitErrorKind.AmountsShort, "Faltam R$ 3,00 pra fechar a conta." },
        { new(10000, 0, Table, new AmountsSplit(new Dictionary<Guid, long> { [You] = 10050 }), new SinglePayer(You)), SplitErrorKind.AmountsOver, "Passou R$ 0,50 do valor da conta." },
        { new(10000, 0, Table, new ItemsSplit([new("Pastel", 0, [You])]), new SinglePayer(You)), SplitErrorKind.ItemWithoutValue, "Falta o valor de Pastel." },
        { new(10000, 0, Table, new ItemsSplit([new(" ", 10000, [])]), new SinglePayer(You)), SplitErrorKind.ItemWithoutConsumers, "Falta marcar quem consumiu o item 1." },
        { new(10000, 0, Table, new ItemsSplit([new("Pastel", 8000, [You])]), new SinglePayer(You)), SplitErrorKind.ItemsShort, "Falta anotar R$ 20,00 pra fechar a conta." },
        { new(10000, 0, Table, new ItemsSplit([new("Pastel", 12345, [You])]), new SinglePayer(You)), SplitErrorKind.ItemsOver, "Os itens passam R$ 23,45 do valor da conta." },
        { new(10000, 0, Table, new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>> { [Aline] = [11000] }, [You]), new SinglePayer(You)), SplitErrorKind.OwnItemsOver, "O que foi consumido passa R$ 10,00 do valor da conta." },
        { new(10000, 0, Table, new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>> { [Aline] = [4000] }, []), new SinglePayer(Aline)), SplitErrorKind.NobodyInDivision, "Sobram R$ 60,00 sem ninguém na divisão." },
        { new(10000, 0, Table, new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>> { [Aline] = [4000] }, [Aline, You]), new SinglePayer(Aline)), SplitErrorKind.OwnAndDivision, "Cada pessoa paga o que consumiu ou entra na divisão, não as duas coisas." },
        { new(10000, 0, Table, new MixedSplit(new Dictionary<Guid, IReadOnlyList<long>> { [Aline] = [.. Enumerable.Repeat(25L, 101)], [Carla] = [.. Enumerable.Repeat(25L, 100)] }, [You]), new SinglePayer(Aline)), SplitErrorKind.TooManyItems, "A conta pode ter até 200 itens." },
        { new(10000, 1000, [You, Aline], new EqualSplit([You, Aline]), new SeveralPayers(new Dictionary<Guid, long> { [You] = 5000 })), SplitErrorKind.PaymentsShort, "Faltam R$ 60,00 no que foi pago pra bater com o total de R$ 110,00." },
        { new(10000, 0, [You, Aline], new EqualSplit([You, Aline]), new SeveralPayers(new Dictionary<Guid, long> { [You] = 7000, [Aline] = 7000 })), SplitErrorKind.PaymentsOver, "O que foi pago passa R$ 40,00 do total de R$ 100,00." },
        { new(10000, 0, [You], new EqualSplit([You]), new SinglePayer(Aline)), SplitErrorKind.UnknownPerson, "Essa pessoa não está na conta." },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public void Cada_motivo_de_a_conta_nao_fechar_tem_a_sua_mensagem(Expense expense, SplitErrorKind kind, string message)
    {
        var error = Error(expense);

        Assert.Equal(kind, error.Kind);
        Assert.Equal(message, error.Message);
    }

    [Theory]
    [InlineData(0, "R$ 0,00")]
    [InlineData(5, "R$ 0,05")]
    [InlineData(123456, "R$ 1.234,56")]
    [InlineData(100_000_000, "R$ 1.000.000,00")]
    public void O_dinheiro_aparece_em_reais(long cents, string text) => Assert.Equal(text, Money.Format(cents));

    [Theory]
    [InlineData(1000, "10%")]
    [InlineData(1050, "10,5%")]
    [InlineData(3333, "33,33%")]
    [InlineData(10000, "100%")]
    public void A_porcentagem_aparece_com_virgula(int basisPoints, string text) => Assert.Equal(text, Money.FormatPercent(basisPoints));
}
