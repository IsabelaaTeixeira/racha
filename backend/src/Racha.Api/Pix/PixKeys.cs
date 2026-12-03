using System.Text.RegularExpressions;

namespace Racha.Api.Pix;

// As chaves Pix (M5): confere o formato de cada tipo, deixa a chave no jeito que o Pix usa e
// mascara para mostrar na tela. A chave inteira só aparece dentro do copia e cola, para quem
// vai pagar ou receber.

/// <summary>Os tipos de chave aceitos, como a API recebe e devolve.</summary>
public static class PixKeyTypes
{
    public const string Cpf = "cpf";
    public const string Phone = "phone";
    public const string Email = "email";

    /// <summary>A chave aleatória (EVP), recomendada por não expor CPF, telefone nem e-mail.</summary>
    public const string Random = "random";

    public static readonly IReadOnlySet<string> All = new HashSet<string>([Cpf, Phone, Email, Random]);
}

public static partial class PixKeys
{
    /// <summary>O maior e-mail que o Pix aceita como chave.</summary>
    public const int EmailMaxLength = 77;

    // Os DDDs que existem no Brasil
    private static readonly HashSet<int> AreaCodes =
    [
        11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 22, 24, 27, 28, 31, 32, 33, 34, 35, 37, 38, 41, 42, 43, 44, 45, 46, 47, 48, 49,
        51, 53, 54, 55, 61, 62, 63, 64, 65, 66, 67, 68, 69, 71, 73, 74, 75, 77, 79, 81, 82, 83, 84, 85, 86, 87, 88, 89,
        91, 92, 93, 94, 95, 96, 97, 98, 99,
    ];

    /// <summary>
    /// A chave no formato do Pix (CPF só com dígitos, celular como +5511987654321, e-mail e chave
    /// aleatória em minúsculas), ou null se não for uma chave válida daquele tipo.
    /// </summary>
    public static string? Normalize(string? type, string? value)
    {
        var text = (value ?? "").Trim();
        switch (type)
        {
            case PixKeyTypes.Cpf:
                var cpf = Digits(text);
                return IsCpf(cpf) ? cpf : null;
            case PixKeyTypes.Phone:
                var phone = Digits(text);
                if (phone.Length is 12 or 13 && phone.StartsWith("55", StringComparison.Ordinal))
                {
                    phone = phone[2..];
                }
                return IsPhone(phone) ? $"+55{phone}" : null;
            case PixKeyTypes.Email:
                var email = text.ToLowerInvariant();
                return email.Length <= EmailMaxLength && EmailPattern().IsMatch(email) ? email : null;
            case PixKeyTypes.Random:
                var random = text.ToLowerInvariant();
                return RandomPattern().IsMatch(random) ? random : null;
            default:
                return null;
        }
    }

    /// <summary>Como a chave aparece na tela: "CPF · •••.456.789-••".</summary>
    public static string Mask(string type, string key) => type switch
    {
        PixKeyTypes.Cpf => $"CPF · •••.{key[3..6]}.{key[6..9]}-••",
        PixKeyTypes.Phone => $"Celular · ({key[3..5]}) •••••-{key[^4..]}",
        PixKeyTypes.Email => $"E-mail · {key[0]}•••{key[key.IndexOf('@', StringComparison.Ordinal)..]}",
        _ => $"Chave aleatória · {key[..4]}•••{key[^4..]}",
    };

    private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit));

    // Os dois dígitos verificadores do CPF; CPFs com todos os dígitos iguais não existem
    private static bool IsCpf(string cpf)
    {
        if (cpf.Length != 11 || cpf.Distinct().Count() == 1)
        {
            return false;
        }
        for (var length = 9; length <= 10; length++)
        {
            var sum = 0;
            for (var i = 0; i < length; i++)
            {
                sum += (cpf[i] - '0') * (length + 1 - i);
            }
            var digit = sum * 10 % 11 % 10;
            if (digit != cpf[length] - '0')
            {
                return false;
            }
        }
        return true;
    }

    // DDD que existe e número de 8 dígitos (fixo) ou de 9 começando com 9 (celular)
    private static bool IsPhone(string phone) =>
        phone.Length is 10 or 11
        && AreaCodes.Contains(int.Parse(phone[..2], System.Globalization.CultureInfo.InvariantCulture))
        && (phone.Length == 10 || phone[2] == '9');

    [GeneratedRegex(@"^[a-z0-9._%+\-]+@[a-z0-9\-]+(\.[a-z0-9\-]+)*\.[a-z]{2,}$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")]
    private static partial Regex RandomPattern();
}
