using System.Globalization;
using System.Text;

namespace Racha.Api.Pix;

/// <summary>
/// O Pix copia e cola (BR Code do Banco Central, Pix estático com valor), o mesmo texto que vai
/// dentro do QR code. É uma sequência de campos com identificador, tamanho e conteúdo, e um
/// dígito de conferência (CRC16) no fim. Os campos seguem o protótipo aprovado.
/// </summary>
public static class BrCode
{
    /// <summary>O maior nome de quem recebe que o padrão aceita.</summary>
    public const int NameMaxLength = 25;

    /// <param name="key">A chave já no formato do Pix (<see cref="PixKeys.Normalize"/>).</param>
    /// <param name="cents">O valor, em centavos.</param>
    /// <param name="name">O nome de quem recebe, como está no racha.</param>
    public static string Payload(string key, long cents, string name)
    {
        var account = Field("00", "BR.GOV.BCB.PIX") + Field("01", key);
        var body = Field("00", "01")
            + Field("26", account)
            + Field("52", "0000")
            + Field("53", "986")
            + Field("54", (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture))
            + Field("58", "BR")
            + Field("59", AsciiName(name))
            + Field("60", "BRASIL")
            + Field("62", Field("05", "***"))
            + "6304";
        return body + Crc16(body);
    }

    /// <summary>O dígito de conferência do padrão (CRC-16/CCITT-FALSE), em 4 letras hexadecimais.</summary>
    public static string Crc16(string text)
    {
        var crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            crc ^= b << 8;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
                crc &= 0xFFFF;
            }
        }
        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    private static string Field(string id, string value) => id + value.Length.ToString("00", CultureInfo.InvariantCulture) + value;

    // As letras acentuadas e a letra sem acento. A API roda sem as tabelas de idioma (imagem
    // chiseled, InvariantGlobalization), então a decomposição Unicode não está disponível.
    private const string Accented = "ÁÀÂÃÄÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇÑ";
    private const string Plain = "AAAAAEEEEIIIIOOOOOUUUUCN";

    // O nome sem acento, em maiúsculas, só com letras, números e espaços (o que os bancos aceitam)
    private static string AsciiName(string name)
    {
        var plain = new StringBuilder();
        foreach (var c in name.ToUpperInvariant())
        {
            var index = Accented.IndexOf(c, StringComparison.Ordinal);
            var letter = index >= 0 ? Plain[index] : c;
            if (letter is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or ' ')
            {
                plain.Append(letter);
            }
        }
        var clean = plain.ToString().Trim();
        clean = clean.Length > NameMaxLength ? clean[..NameMaxLength].TrimEnd() : clean;
        return clean.Length == 0 ? "RACHA" : clean;
    }
}
