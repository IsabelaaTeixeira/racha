using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Racha.Api.Groups;

/// <summary>Os nomes de racha e de pessoa, do jeito que entram no banco.</summary>
public static partial class MemberNames
{
    /// <summary>
    /// O nome sem espaços nas pontas e com espaços simples no meio, sem letras invisíveis, de 1
    /// até o limite e sem caracteres de controle; ou null se não servir.
    /// </summary>
    public static string? Normalize(string? name, int maxLength)
    {
        if (name is null || name.Length > maxLength * 4)
        {
            return null;
        }
        var clean = Spaces().Replace(WithoutInvisible(name), " ").Trim();
        if (clean.Length == 0 || clean.Length > maxLength || clean.Any(char.IsControl))
        {
            return null;
        }
        return clean;
    }

    /// <summary>A chave que não deixa haver duas "Aline" (ou "aline") no mesmo racha.</summary>
    public static string Key(string normalizedName) => normalizedName.ToLowerInvariant();

    /// <summary>
    /// Tira o que não aparece na tela: com isso, alguém entraria no racha com um nome que parece o
    /// de outra pessoa, mas não é igual, ou de trás para frente. Sai em vez de ser recusado porque
    /// às vezes vem junto num texto copiado, sem a pessoa saber. Dentro de um emoji, a emenda
    /// (família, profissões) e o seletor que dá a cor ficam.
    /// </summary>
    private static string WithoutInvisible(string name)
    {
        var runes = name.EnumerateRunes().ToArray();
        var clean = new StringBuilder(name.Length);
        var last = default(Rune);
        for (var i = 0; i < runes.Length; i++)
        {
            var next = i + 1 < runes.Length ? runes[i + 1] : default;
            var keep = runes[i].Value switch
            {
                EmojiJoiner => (last.Value == EmojiStyle || IsSymbol(last)) && IsSymbol(next),
                EmojiStyle => IsSymbol(last) || next.Value == Keycap,
                // Espaços em branco que o Unicode conta como letra, símbolo ou acento
                0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x2800 or 0x3164 or 0xFFA0 => false,
                (>= 0xFE00 and < EmojiStyle) or (>= 0xE0100 and <= 0xE01EF) => false,
                _ => Rune.GetUnicodeCategory(runes[i]) != UnicodeCategory.Format,
            };
            if (keep)
            {
                clean.Append(runes[i].ToString());
                last = runes[i];
            }
        }
        return clean.ToString();
    }

    private const int EmojiJoiner = 0x200D;
    private const int EmojiStyle = 0xFE0F;
    private const int Keycap = 0x20E3;

    // Os emojis são símbolos, e os tons de pele, modificadores
    private static bool IsSymbol(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.MathSymbol;

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
