using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Racha.Api.Accounts;

/// <summary>
/// Os códigos de 6 dígitos do e-mail de login. O banco guarda só um HMAC-SHA256 de cada
/// código, com uma chave que existe só na memória da API: com 1 milhão de códigos possíveis,
/// um hash comum seria descoberto na hora por quem lesse o banco; sem a chave, não.
///
/// A chave nasce a cada vez que a API sobe, então reiniciar a API invalida os códigos
/// pendentes (os links continuam valendo). Com mais de uma instância da API, ela teria de
/// vir da configuração, igual para todas.
/// </summary>
public sealed class LoginCodes
{
    public const int Length = 6;

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    /// <summary>Um código aleatório de 6 dígitos (pode começar com zero).</summary>
    public static string Generate() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>
    /// O código como a pessoa digitou, sem espaços nem hífens (ex.: "123 456"), ou null se não
    /// forem 6 dígitos.
    /// </summary>
    public static string? Normalize(string? code)
    {
        if (code is null || code.Length > 20)
        {
            return null;
        }
        var digits = new string([.. code.Where(c => c is not (' ' or '-'))]);
        return digits.Length == Length && digits.All(char.IsAsciiDigit) ? digits : null;
    }

    /// <summary>O hash do código, amarrado ao pedido: o mesmo código em outro pedido dá outro hash.</summary>
    public byte[] Hash(Guid linkId, string code) =>
        HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes($"{linkId:N}:{code}"));

    /// <summary>Confere o código em tempo constante: a demora da resposta não dá pista dos dígitos.</summary>
    public bool Matches(Guid linkId, string code, byte[] expected) =>
        CryptographicOperations.FixedTimeEquals(Hash(linkId, code), expected);
}
