using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Racha.Api.Tests.Support;
using Racha.Api.Visits;

namespace Racha.Api.Tests;

/// <summary>
/// A contagem de visitas pelos registros do Caddy sem o final do IP (passo 3 da publicação,
/// decisão de 23/12/2026): só os totais por dia ficam guardados.
/// </summary>
public sealed class VisitTests(TestDatabase database) : IClassFixture<TestDatabase>, IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private const string Firefox = "Mozilla/5.0 (X11; Linux x86_64; rv:150.0) Gecko/20100101 Firefox/150.0";
    private const string Phone = "Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148";

    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    private readonly string _logs = Directory.CreateTempSubdirectory("racha-registros-").FullName;

    public void Dispose() => Directory.Delete(_logs, recursive: true);

    // Uma linha do registro de acesso do Caddy, como ele escreve (format filter com ip_mask)
    private static string Line(
        DateTimeOffset at, string uri, string ip = "177.10.20.0", string agent = Firefox, int status = 200, string method = "GET") =>
        JsonSerializer.Serialize(new
        {
            level = "info",
            ts = at.ToUnixTimeMilliseconds() / 1000.0,
            logger = "http.log.access.racha",
            msg = "handled request",
            request = new
            {
                remote_ip = ip,
                client_ip = ip,
                proto = "HTTP/2.0",
                method,
                host = "racha.dev",
                uri,
                headers = new Dictionary<string, string[]> { ["User-Agent"] = [agent] },
            },
            status,
        });

    [Theory]
    [InlineData("/", "inicio")]
    [InlineData("/?utm_source=whatsapp", "inicio")]
    [InlineData("/privacidade", "privacidade")]
    [InlineData("/termos", "termos")]
    [InlineData("/entrar", "entrar")]
    [InlineData("/entrar/email", "entrar")]
    [InlineData("/c/um-convite", "convite")]
    [InlineData("/r/AbCdEfGhIjKlMnOpQrStUv", "consulta")]
    [InlineData("/perfil", "app")]
    public void Cada_pagina_cai_no_seu_grupo(string uri, string page)
    {
        var view = AccessLog.Parse(Line(Now, uri));

        Assert.NotNull(view);
        Assert.Equal(page, view.Page);
        Assert.Equal(new DateOnly(2026, 11, 19), view.Day);
    }

    [Theory]
    [InlineData("/api/me", 200, "GET", Firefox)]
    [InlineData("/assets/index-abc123.js", 200, "GET", Firefox)]
    [InlineData("/sw.js", 200, "GET", Firefox)]
    [InlineData("/manifest.webmanifest", 200, "GET", Firefox)]
    [InlineData("/nao-existe", 404, "GET", Firefox)]
    [InlineData("/", 200, "POST", Firefox)]
    [InlineData("/", 200, "GET", "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)")]
    [InlineData("/c/um-convite", 200, "GET", "WhatsApp/2.23 (link preview)")]
    public void A_API_os_arquivos_os_erros_e_os_robos_nao_contam(string uri, int status, string method, string agent) =>
        Assert.Null(AccessLog.Parse(Line(Now, uri, agent: agent, status: status, method: method)));

    [Fact]
    public void Pagina_que_o_navegador_ja_tinha_tambem_conta() =>
        Assert.NotNull(AccessLog.Parse(Line(Now, "/", status: 304)));

    [Theory]
    [InlineData("")]
    [InlineData("{\"level\":\"info\",\"ts\":17")]
    [InlineData("não é JSON")]
    [InlineData("{\"ts\":1,\"status\":200}")]
    public void Linha_cortada_ou_estranha_e_ignorada(string line) => Assert.Null(AccessLog.Parse(line));

    [Fact]
    public async Task Soma_os_dias_que_terminaram_com_os_arquivos_compactados_e_guarda_so_os_totais()
    {
        var anteontem = Now.AddDays(-2);
        var ontem = Now.AddDays(-1);
        // O dia de anteontem já foi para um arquivo compactado, como o Caddy faz à meia-noite
        await using (var gz = new GZipStream(File.Create(Path.Combine(_logs, "acesso-2026-11-18T00-00-00.000.log.gz")), CompressionLevel.Fastest))
        await using (var writer = new StreamWriter(gz))
        {
            await writer.WriteLineAsync(Line(anteontem, "/"));
            await writer.WriteLineAsync(Line(anteontem.AddMinutes(5), "/privacidade"));
        }
        await File.WriteAllLinesAsync(Path.Combine(_logs, "acesso.log"),
        [
            Line(ontem, "/"),
            Line(ontem.AddMinutes(1), "/", ip: "200.1.2.0", agent: Phone),
            // A mesma pessoa de novo: mais uma visita, o mesmo visitante
            Line(ontem.AddMinutes(2), "/"),
            Line(ontem.AddMinutes(3), "/termos", ip: "200.1.2.0", agent: Phone),
            Line(ontem.AddMinutes(4), "/api/me"),
            Line(ontem.AddMinutes(5), "/assets/index.js"),
            // Hoje ainda não acabou: fica para amanhã
            Line(Now.AddHours(-1), "/"),
        ], Cancellation);

        await using var db = database.CreateContext();
        await db.DailyVisits.ExecuteDeleteAsync(Cancellation);
        var totals = Totals(db, _logs);

        Assert.Equal(2, await totals.SummarizeAsync(Cancellation));
        Assert.Equal(0, await totals.SummarizeAsync(Cancellation));

        var rows = await db.DailyVisits.AsNoTracking().OrderBy(v => v.Day).ThenBy(v => v.Page).ToListAsync(Cancellation);
        Assert.Equal(
        [
            "2026-11-17 inicio 1/1",
            "2026-11-17 privacidade 1/1",
            "2026-11-17 total 2/1",
            "2026-11-18 inicio 3/2",
            "2026-11-18 termos 1/1",
            "2026-11-18 total 4/2",
        ], rows.Select(r => $"{r.Day:yyyy-MM-dd} {r.Page} {r.Views}/{r.Visitors}"));
    }

    [Fact]
    public async Task Um_dia_sem_visitas_fica_marcado_e_sem_a_pasta_nada_e_contado()
    {
        await using var db = database.CreateContext();
        await db.DailyVisits.ExecuteDeleteAsync(Cancellation);

        Assert.Equal(0, await Totals(db, null).SummarizeAsync(Cancellation));
        Assert.Equal(0, await Totals(db, Path.Combine(_logs, "nao-existe")).SummarizeAsync(Cancellation));
        Assert.False(await db.DailyVisits.AnyAsync(Cancellation));

        Assert.Equal(1, await Totals(db, _logs).SummarizeAsync(Cancellation));
        var row = await db.DailyVisits.AsNoTracking().SingleAsync(Cancellation);
        Assert.Equal((new DateOnly(2026, 11, 18), VisitPages.Total, 0, 0), (row.Day, row.Page, row.Views, row.Visitors));
    }

    private static VisitTotals Totals(Racha.Api.Data.RachaDbContext db, string? directory) =>
        new(db, Options.Create(new VisitsOptions { LogDirectory = directory }), new FakeTime(Now));
}
