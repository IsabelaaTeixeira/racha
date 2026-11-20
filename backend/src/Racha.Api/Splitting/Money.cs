using System.Globalization;

namespace Racha.Api.Splitting;

/// <summary>
/// Dinheiro no Racha: sempre centavos inteiros (long), nunca número com vírgula, para nenhum
/// centavo sumir ou aparecer do nada nas contas.
/// </summary>
public static class Money
{
    /// <summary>O valor em reais, como o app mostra: "R$ 1.234,56".</summary>
    public static string Format(long cents)
    {
        var sign = cents < 0 ? "-" : "";
        var abs = Math.Abs(cents);
        var reais = (abs / 100).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');
        return $"{sign}R$ {reais},{abs % 100:00}";
    }

    /// <summary>Uma porcentagem em centésimos de ponto (1050 = 10,5%), como o app mostra: "10,5%".</summary>
    public static string FormatPercent(int basisPoints)
    {
        var whole = basisPoints / 100;
        var fraction = basisPoints % 100;
        if (fraction == 0)
        {
            return $"{whole}%";
        }
        return fraction % 10 == 0 ? $"{whole},{fraction / 10}%" : $"{whole},{fraction:00}%";
    }
}
