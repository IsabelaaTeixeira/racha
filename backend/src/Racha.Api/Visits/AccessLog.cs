using System.IO.Compression;
using System.Text.Json;

namespace Racha.Api.Visits;

/// <summary>
/// Lê os registros de acesso do Caddy (uma linha JSON por pedido) e separa as páginas vistas.
/// Os arquivos ficam numa pasta só deles: o atual (.log) e os dos dias anteriores, que o Caddy
/// compacta (.log.gz). Ver o Caddyfile do site.
/// </summary>
public static class AccessLog
{
    /// <summary>Uma página pedida: o dia (em UTC), o grupo de páginas e quem pediu, por aproximação.</summary>
    public sealed record PageView(DateOnly Day, string Page, string Visitor);

    // Robôs de busca e de pré-visualização de links se apresentam assim no navegador
    private static readonly string[] BotMarks = ["bot", "crawl", "spider", "slurp", "preview", "facebookexternalhit"];

    /// <summary>As linhas de todos os registros da pasta, dos compactados também.</summary>
    public static IEnumerable<string> ReadLines(string directory)
    {
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            var compressed = path.EndsWith(".log.gz", StringComparison.Ordinal);
            if (!compressed && !path.EndsWith(".log", StringComparison.Ordinal))
            {
                continue;
            }
            // O Caddy continua escrevendo no arquivo atual enquanto ele é lido
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using Stream content = compressed ? new GZipStream(file, CompressionMode.Decompress) : file;
            using var reader = new StreamReader(content);
            while (reader.ReadLine() is { } line)
            {
                yield return line;
            }
        }
    }

    /// <summary>
    /// A página vista numa linha do registro, ou null se a linha não for uma página: a API, os
    /// arquivos do site (JS, CSS, ícones), um erro, um robô ou uma linha cortada no meio.
    /// </summary>
    public static PageView? Parse(string line)
    {
        try
        {
            using var entry = JsonDocument.Parse(line);
            var root = entry.RootElement;
            if (!root.TryGetProperty("ts", out var ts) || !ts.TryGetDouble(out var seconds) ||
                !root.TryGetProperty("status", out var status) || !status.TryGetInt32(out var code) ||
                !root.TryGetProperty("request", out var request) ||
                request.GetProperty("method").GetString() != "GET")
            {
                return null;
            }
            // 304: o navegador já tinha a página e só conferiu se ela mudou; também é uma visita
            if (code is not (StatusCodes.Status200OK or StatusCodes.Status304NotModified))
            {
                return null;
            }
            var uri = request.GetProperty("uri").GetString() ?? "";
            var page = PageOf(uri.Split('?', 2)[0]);
            var agent = UserAgent(request);
            if (page is null || agent is null || IsBot(agent))
            {
                return null;
            }
            var ip = request.TryGetProperty("client_ip", out var client) ? client.GetString() : null;
            var day = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000)).UtcDateTime);
            return new PageView(day, page, $"{ip}|{agent}");
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>O grupo de uma página do site, ou null se o endereço não for uma página.</summary>
    public static string? PageOf(string path)
    {
        if (path == "/api" || path.StartsWith("/api/", StringComparison.Ordinal) || path.StartsWith("/assets/", StringComparison.Ordinal))
        {
            return null;
        }
        // Um ponto no fim do endereço é um arquivo (sw.js, favicon.ico, manifest.webmanifest)
        if (path[(path.LastIndexOf('/') + 1)..].Contains('.', StringComparison.Ordinal))
        {
            return null;
        }
        return path switch
        {
            "/" => VisitPages.Home,
            "/privacidade" => VisitPages.Privacy,
            "/termos" => VisitPages.Terms,
            _ when path == "/entrar" || path.StartsWith("/entrar/", StringComparison.Ordinal) => VisitPages.SignIn,
            _ when path.StartsWith("/c/", StringComparison.Ordinal) => VisitPages.Invite,
            _ when path.StartsWith("/r/", StringComparison.Ordinal) => VisitPages.View,
            _ => VisitPages.App,
        };
    }

    private static string? UserAgent(JsonElement request) =>
        request.TryGetProperty("headers", out var headers) &&
        headers.TryGetProperty("User-Agent", out var values) &&
        values.ValueKind == JsonValueKind.Array && values.GetArrayLength() > 0
            ? values[0].GetString()
            : null;

    private static bool IsBot(string agent) =>
        BotMarks.Any(mark => agent.Contains(mark, StringComparison.OrdinalIgnoreCase));
}
