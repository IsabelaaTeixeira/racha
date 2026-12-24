using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Racha.Api.Accounts;
using Racha.Api.Backup;
using Racha.Api.Data;
using Racha.Api.Tests.Support;

namespace Racha.Api.Tests;

/// <summary>
/// O identificador das contas excluídas vai para fora do servidor na hora, para a exclusão ser
/// refeita se uma cópia de segurança for usada (decisão de 23/12/2026).
/// </summary>
public sealed class BackupTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, string?> Configured = new()
    {
        ["Backup:Endpoint"] = "https://s3.teste.backblazeb2.com",
        ["Backup:Region"] = "teste",
        ["Backup:Bucket"] = "racha-teste",
        ["Backup:KeyId"] = TestKeys.BackupId,
        ["Backup:Key"] = TestKeys.Backup,
    };

    private static async Task<Guid> SignUpAsync(RachaApp app, HttpClient client, string email)
    {
        var login = await app.LoginAsync(client, email);
        await client.PatchAsJsonAsync(Routes.Me, new { name = "Bia" }, Cancellation);
        return login.User.Id;
    }

    private async Task<DeletedAccount> DeletedAsync(Guid userId)
    {
        await using var db = database.CreateContext();
        return await db.DeletedAccounts.AsNoTracking().SingleAsync(d => d.UserId == userId, Cancellation);
    }

    /// <summary>
    /// Os pedidos sobre uma conta. A API também faz uma rodada da limpeza ao subir, que pode mandar
    /// os atrasados de outros testes.
    /// </summary>
    private static List<FakeBackblaze.SentRequest> RequestsFor(RachaApp app, Guid userId) =>
        [.. app.Backblaze.Requests.Where(r => r.Uri!.AbsolutePath.EndsWith(userId.ToString(), StringComparison.Ordinal))];

    [Fact]
    public void A_assinatura_confere_com_o_exemplo_da_documentacao_da_AWS()
    {
        // "Example: GET Object", em Signature Calculations for the Authorization Header (Amazon S3)
        const string emptyHash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = "examplebucket.s3.amazonaws.com",
            ["range"] = "bytes=0-9",
            ["x-amz-content-sha256"] = emptyHash,
            ["x-amz-date"] = "20130524T000000Z",
        };

        var authorization = S3Signature.Authorization(
            "GET", "/test.txt", headers, emptyHash, "us-east-1", "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY");

        Assert.Equal(
            "AWS4-HMAC-SHA256 Credential=AKIAIOSFODNN7EXAMPLE/20130524/us-east-1/s3/aws4_request,"
            + "SignedHeaders=host;range;x-amz-content-sha256;x-amz-date,"
            + "Signature=f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41",
            authorization);
    }

    [Fact]
    public async Task Excluir_manda_so_o_identificador_para_fora_do_servidor()
    {
        await using var app = new RachaApp(database, settings: Configured);
        using var client = app.CreateApiClient();
        var userId = await SignUpAsync(app, client, "envio-bia@exemplo.com");

        var response = await client.DeleteAsync(Routes.Me, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var request = Assert.Single(RequestsFor(app, userId));
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal(new Uri($"https://s3.teste.backblazeb2.com/racha-teste/excluidas/20261119T120000Z_{userId}"), request.Uri);
        Assert.Equal("", request.Body);
        Assert.StartsWith($"AWS4-HMAC-SHA256 Credential={TestKeys.BackupId}/20261119/teste/s3/aws4_request,", request.Authorization, StringComparison.Ordinal);
        Assert.Equal(app.Time.GetUtcNow(), (await DeletedAsync(userId)).ArchivedAt);
        // O log não guarda o identificador nem a chave
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains(userId.ToString(), StringComparison.Ordinal) && m.Contains("excluidas", StringComparison.Ordinal));
        Assert.DoesNotContain(app.Logs.Messages, m => m.Contains(TestKeys.Backup, StringComparison.Ordinal));
    }

    public static TheoryData<string> Outages => ["recusa", "sem conexão", "demora"];

    [Theory]
    [MemberData(nameof(Outages))]
    public async Task Com_o_Backblaze_fora_do_ar_a_exclusao_acontece_e_o_envio_e_repetido(string outage)
    {
        await using var app = new RachaApp(database, settings: Configured);
        using var client = app.CreateApiClient();
        var userId = await SignUpAsync(app, client, $"fora-{outage.Length}@exemplo.com");
        switch (outage)
        {
            case "recusa":
                app.Backblaze.Respond = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                break;
            case "sem conexão":
                app.Backblaze.Failure = new HttpRequestException(HttpRequestError.ConnectionError);
                break;
            default:
                app.Backblaze.Failure = new TaskCanceledException("tempo esgotado", new TimeoutException());
                break;
        }

        var response = await client.DeleteAsync(Routes.Me, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await DeletedAsync(userId)).ArchivedAt);
        Assert.Contains(app.Logs.Messages, m => m.Contains("identificador de uma conta excluída", StringComparison.Ordinal));

        // Quando volta, a limpeza de hora em hora manda, com o mesmo nome
        var first = RequestsFor(app, userId)[0];
        app.Backblaze.Respond = () => new HttpResponseMessage(HttpStatusCode.OK);
        app.Backblaze.Failure = null;
        app.Time.Advance(TimeSpan.FromHours(1));
        await app.Services.GetRequiredService<ExpiredRecordsCleanup>().RunOnceAsync(Cancellation);

        Assert.Equal(first.Uri, RequestsFor(app, userId)[^1].Uri);
        Assert.Equal(app.Time.GetUtcNow(), (await DeletedAsync(userId)).ArchivedAt);

        // Uma vez só: o que já foi não vai de novo
        var sent = RequestsFor(app, userId).Count;
        await app.Services.GetRequiredService<ExpiredRecordsCleanup>().RunOnceAsync(Cancellation);
        Assert.Equal(sent, RequestsFor(app, userId).Count);
    }

    [Fact]
    public async Task Com_varios_atrasados_a_primeira_falha_encerra_a_rodada()
    {
        await using var app = new RachaApp(database, settings: Configured);
        app.Backblaze.Failure = new HttpRequestException(HttpRequestError.ConnectionError);
        // Os mais antigos entre todos os testes, para serem os primeiros da fila
        var (oldest, next) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var db = database.CreateContext())
        {
            db.DeletedAccounts.AddRange(
                new DeletedAccount { UserId = next, DeletedAt = app.Time.GetUtcNow() - TimeSpan.FromDays(2) },
                new DeletedAccount { UserId = oldest, DeletedAt = app.Time.GetUtcNow() - TimeSpan.FromDays(3) });
            await db.SaveChangesAsync(Cancellation);
        }

        await app.Services.GetRequiredService<ExpiredRecordsCleanup>().RunOnceAsync(Cancellation);

        Assert.NotEmpty(RequestsFor(app, oldest));
        Assert.Empty(RequestsFor(app, next));
    }

    [Fact]
    public async Task Com_o_backup_desligado_nada_sai_do_servidor()
    {
        var settings = new Dictionary<string, string?>(Configured) { ["Backup:Enabled"] = "false" };
        await using var app = new RachaApp(database, settings: settings);
        using var client = app.CreateApiClient();
        var userId = await SignUpAsync(app, client, "desligado-bia@exemplo.com");

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(Routes.Me, Cancellation)).StatusCode);

        Assert.Empty(app.Backblaze.Requests);
        Assert.Null((await DeletedAsync(userId)).ArchivedAt);
    }

    [Theory]
    [InlineData("Backup:KeyId", "")]
    [InlineData("Backup:Key", "com\nquebra")]
    [InlineData("Backup:Bucket", "")]
    [InlineData("Backup:Region", "")]
    [InlineData("Backup:Endpoint", "http://s3.teste.backblazeb2.com")]
    public async Task Em_producao_a_API_nao_sobe_sem_o_destino_do_backup(string key, string value)
    {
        var settings = new Dictionary<string, string?>(Configured) { [key] = value };
        await using var app = new RachaApp(database, "Production", settings);

        Assert.Contains("Backup__", app.StartupError(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Em_producao_da_para_desligar_o_backup_de_proposito()
    {
        await using var app = new RachaApp(database, "Production", new Dictionary<string, string?>
        {
            ["Backup:Enabled"] = "false",
            ["Backup:KeyId"] = "",
            ["Backup:Key"] = "",
        });
        using var client = app.CreateApiClient(https: true);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/api/health", UriKind.Relative), Cancellation)).StatusCode);
    }

    [Fact]
    public async Task O_passo_de_banco_do_deploy_refaz_as_exclusoes_antes_de_a_API_subir()
    {
        await using var app = new RachaApp(database, settings: Configured);
        using var client = app.CreateApiClient();
        var userId = await SignUpAsync(app, client, "volta-bia@exemplo.com");
        // Uma cópia restaurada trouxe a conta de volta, e a lista de fora trouxe o identificador
        await using (var db = database.CreateContext())
        {
            db.DeletedAccounts.Add(new DeletedAccount { UserId = userId, DeletedAt = app.Time.GetUtcNow(), ArchivedAt = app.Time.GetUtcNow() });
            await db.SaveChangesAsync(Cancellation);
        }

        await DatabaseUpdate.RunAsync(app.Services, Cancellation);

        await using (var db = database.CreateContext())
        {
            Assert.False(await db.Users.AnyAsync(u => u.Id == userId, Cancellation));
        }
    }
}
