using System.Security.Cryptography;
using System.Text;

namespace Racha.Api.Backup;

/// <summary>
/// A assinatura que o Backblaze pede na API compatível com o S3 (AWS Signature Version 4). A chave
/// nunca vai no pedido, só a assinatura feita com ela, que vale por poucos minutos.
/// </summary>
public static class S3Signature
{
    private const string Algorithm = "AWS4-HMAC-SHA256";

    /// <summary>O valor do cabeçalho Authorization.</summary>
    /// <param name="path">O caminho já codificado, como vai no pedido. Este app não usa a query.</param>
    /// <param name="headers">Os cabeçalhos assinados, com o nome em minúsculas e em ordem, entre eles o x-amz-date.</param>
    /// <param name="payloadHash">O SHA-256 do corpo, em hexadecimal minúsculo.</param>
    public static string Authorization(
        string method, string path, SortedDictionary<string, string> headers, string payloadHash, string region, string keyId, string key)
    {
        var timestamp = headers["x-amz-date"];
        var day = timestamp[..8];
        var scope = $"{day}/{region}/s3/aws4_request";
        var signedHeaders = string.Join(';', headers.Keys);
        var canonicalHeaders = string.Concat(headers.Select(h => $"{h.Key}:{h.Value}\n"));
        var canonicalRequest = $"{method}\n{path}\n\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";
        var toSign = $"{Algorithm}\n{timestamp}\n{scope}\n{Hash(canonicalRequest)}";

        var signingKey = Encoding.UTF8.GetBytes($"AWS4{key}");
        foreach (var part in (string[])[day, region, "s3", "aws4_request"])
        {
            signingKey = Hmac(signingKey, part);
        }
        return $"{Algorithm} Credential={keyId}/{scope},SignedHeaders={signedHeaders},Signature={Convert.ToHexStringLower(Hmac(signingKey, toSign))}";
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static byte[] Hmac(byte[] key, string text) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text));
}
