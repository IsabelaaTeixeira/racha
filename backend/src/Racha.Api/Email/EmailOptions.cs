using System.Net.Mail;

namespace Racha.Api.Email;

/// <summary>O envio de e-mail, pelo Resend (decisão de 05/12/2026).</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>
    /// Desligado, pedir o link de login responde que o envio está indisponível e os avisos não
    /// saem. Serve ao stack local, que roda como produção mas não deve mandar nada para fora.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>A chave da API do Resend, um segredo. Em produção vem do .env do servidor.</summary>
    public string? ResendApiKey { get; set; }

    /// <summary>O remetente, como "Racha &lt;avisos@racha.dev&gt;".</summary>
    public string? From { get; set; }

    /// <summary>Para onde vão as respostas, como contato@racha.dev.</summary>
    public string? ReplyTo { get; set; }

    public bool UsesResend => Enabled && !string.IsNullOrWhiteSpace(ResendApiKey);

    /// <summary>
    /// As chaves do Resend começam com "re_" e só têm letras, números e "_". Conferir isso
    /// também impede que uma quebra de linha no .env vá parar no cabeçalho do pedido.
    /// </summary>
    public static bool IsValidKey(string? key) =>
        key is { Length: > 3 and <= 200 }
        && key.StartsWith("re_", StringComparison.Ordinal)
        && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Um endereço como "avisos@racha.dev" ou "Racha &lt;avisos@racha.dev&gt;", numa linha só.</summary>
    public static bool IsValidAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 200
        && !value.Any(char.IsControl)
        && MailAddress.TryCreate(value, out _);
}
