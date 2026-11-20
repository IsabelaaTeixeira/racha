using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace Racha.Api.Accounts;

/// <summary>
/// Tokens de sessão e de link: 32 bytes do gerador criptográfico (256 bits, impossíveis de
/// adivinhar), em base64url para caber em cookie e em URL. O banco guarda só o SHA-256.
/// Um hash lento, como o de senha, não é necessário: o token já é aleatório e longo.
/// </summary>
public static class Tokens
{
    private const int TokenBytes = 32;

    public static string Generate() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>O hash do token, ou null se o texto não for um token deste formato.</summary>
    public static byte[]? Hash(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 64)
        {
            return null;
        }
        byte[] bytes;
        try
        {
            bytes = WebEncoders.Base64UrlDecode(token);
        }
        catch (FormatException)
        {
            return null;
        }
        return bytes.Length == TokenBytes ? SHA256.HashData(bytes) : null;
    }
}
