using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Racha.Api.Pix;

/// <summary>Configuração do Pix, lida da seção "Pix".</summary>
public sealed class PixOptions
{
    public const string Section = "Pix";

    /// <summary>
    /// A chave que criptografa as chaves Pix no banco: 32 bytes em base64 (gere com
    /// "openssl rand -base64 32"). Obrigatória fora do desenvolvimento. Fica fora do banco: quem
    /// lesse o banco não leria nenhuma chave Pix. Trocar esta chave torna ilegíveis as chaves
    /// Pix guardadas.
    /// </summary>
    public string? EncryptionKey { get; set; }

    public static bool IsValidKey(string? value)
    {
        if (value is null)
        {
            return false;
        }
        Span<byte> bytes = stackalloc byte[64];
        return Convert.TryFromBase64String(value, bytes, out var written) && written == 32;
    }
}

/// <summary>
/// Criptografa as chaves Pix com AES-GCM, que também detecta qualquer alteração no texto
/// guardado. O id do dono (pessoa ou conta) entra como dado associado: uma chave copiada para a
/// linha de outra pessoa não abre.
/// </summary>
public sealed class PixCrypto(IOptions<PixOptions> options, IHostEnvironment environment)
{
    // Só no desenvolvimento, sem chave configurada: uma chave fixa que não vale em nenhum outro lugar
    private static readonly byte[] DevelopmentKey = SHA256.HashData("racha-desenvolvimento-pix-nunca-use-em-producao"u8);

    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private byte[] Key => options.Value.EncryptionKey is { } key
        ? Convert.FromBase64String(key)
        : environment.IsDevelopment() ? DevelopmentKey : throw new InvalidOperationException("Falta Pix__EncryptionKey");

    /// <summary>A chave criptografada, em base64 (nonce, texto cifrado e etiqueta).</summary>
    public string Encrypt(string key, Guid owner)
    {
        var plain = Encoding.UTF8.GetBytes(key);
        var sealedBytes = new byte[NonceBytes + plain.Length + TagBytes];
        var nonce = sealedBytes.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Key, TagBytes);
        aes.Encrypt(nonce, plain, sealedBytes.AsSpan(NonceBytes, plain.Length), sealedBytes.AsSpan(NonceBytes + plain.Length), owner.ToByteArray());
        return Convert.ToBase64String(sealedBytes);
    }

    /// <summary>A chave aberta. Falha se o texto foi alterado ou se não é do <paramref name="owner"/>.</summary>
    public string Decrypt(string encrypted, Guid owner)
    {
        var sealedBytes = Convert.FromBase64String(encrypted);
        var length = sealedBytes.Length - NonceBytes - TagBytes;
        var plain = new byte[length];
        using var aes = new AesGcm(Key, TagBytes);
        aes.Decrypt(
            sealedBytes.AsSpan(0, NonceBytes),
            sealedBytes.AsSpan(NonceBytes, length),
            sealedBytes.AsSpan(NonceBytes + length),
            plain,
            owner.ToByteArray());
        return Encoding.UTF8.GetString(plain);
    }
}
