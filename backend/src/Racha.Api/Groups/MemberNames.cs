using System.Text.RegularExpressions;

namespace Racha.Api.Groups;

/// <summary>Os nomes de racha e de pessoa, do jeito que entram no banco.</summary>
public static partial class MemberNames
{
    /// <summary>
    /// O nome sem espaços nas pontas e com espaços simples no meio, de 1 até o limite e sem
    /// caracteres de controle; ou null se não servir.
    /// </summary>
    public static string? Normalize(string? name, int maxLength)
    {
        if (name is null || name.Length > maxLength * 4)
        {
            return null;
        }
        var clean = Spaces().Replace(name.Trim(), " ");
        if (clean.Length == 0 || clean.Length > maxLength || clean.Any(char.IsControl))
        {
            return null;
        }
        return clean;
    }

    /// <summary>A chave que não deixa haver duas "Ana" (ou "ana") no mesmo racha.</summary>
    public static string Key(string normalizedName) => normalizedName.ToLowerInvariant();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
