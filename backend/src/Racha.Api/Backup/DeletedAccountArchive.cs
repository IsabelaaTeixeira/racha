using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Racha.Api.Accounts;
using Racha.Api.Data;

namespace Racha.Api.Backup;

/// <summary>
/// Guarda fora do servidor o identificador aleatório de cada conta excluída, sem nome nem e-mail
/// (decisão de 23/12/2026). Se o banco se perder, a restauração junta esta lista à cópia, e as
/// contas excluídas depois dela não voltam. Cada uma é um arquivo vazio, com os dados no nome:
/// excluidas/20261223T120000Z_&lt;identificador&gt;. O Backblaze apaga os arquivos no prazo das cópias.
/// </summary>
public sealed partial class DeletedAccountArchive(
    RachaDbContext db,
    IHttpClientFactory clients,
    IOptions<BackupOptions> options,
    TimeProvider time,
    ILogger<DeletedAccountArchive> logger)
{
    public const string HttpClientName = "backblaze";

    public const string Folder = "excluidas";

    // O SHA-256 de um corpo vazio
    private static readonly string EmptyHash = S3Signature.Hash("");

    /// <summary>
    /// Manda os identificadores que ainda não foram, do mais antigo para o mais novo, e marca os que
    /// chegaram. Para na primeira falha, sem erro: a limpeza de hora em hora tenta de novo.
    /// </summary>
    public async Task SendPendingAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured)
        {
            return;
        }
        var pending = await db.DeletedAccounts
            .Where(d => d.ArchivedAt == null)
            .OrderBy(d => d.DeletedAt)
            .ToListAsync(cancellationToken);
        foreach (var account in pending)
        {
            if (!await PutAsync(account, cancellationToken))
            {
                return;
            }
            account.ArchivedAt = time.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<bool> PutAsync(DeletedAccount account, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var deletedAt = Timestamp(account.DeletedAt);
        var address = new Uri(settings.Endpoint!, $"/{settings.Bucket}/{Folder}/{deletedAt}_{account.UserId}");
        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = address.Authority,
            ["x-amz-content-sha256"] = EmptyHash,
            ["x-amz-date"] = Timestamp(time.GetUtcNow()),
        };
        using var request = new HttpRequestMessage(HttpMethod.Put, address) { Content = new ByteArrayContent([]) };
        foreach (var (name, value) in headers.Where(h => h.Key != "host"))
        {
            request.Headers.Add(name, value);
        }
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            S3Signature.Authorization("PUT", address.AbsolutePath, headers, EmptyHash, settings.Region!, settings.KeyId!, settings.Key!));

        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }
            Refused(logger, (int)response.StatusCode);
        }
        catch (HttpRequestException exception)
        {
            Unreachable(logger, exception.HttpRequestError);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TimedOut(logger);
        }
        return false;
    }

    private static string Timestamp(DateTimeOffset moment) =>
        moment.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Error, Message = "O Backblaze recusou o identificador de uma conta excluída: {Status}. Nova tentativa em uma hora; se repetir, confira a chave e o bucket.")]
    private static partial void Refused(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O identificador de uma conta excluída não saiu: sem conexão com o Backblaze ({Reason}). Nova tentativa em uma hora.")]
    private static partial void Unreachable(ILogger logger, HttpRequestError reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O identificador de uma conta excluída não saiu: o Backblaze demorou demais para responder. Nova tentativa em uma hora.")]
    private static partial void TimedOut(ILogger logger);
}
