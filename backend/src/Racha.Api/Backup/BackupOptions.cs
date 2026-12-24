namespace Racha.Api.Backup;

/// <summary>
/// Onde ficam as cópias de segurança (Backblaze B2, pela API compatível com o S3). A API só manda
/// para lá o identificador das contas excluídas; a cópia do banco é feita pelo container de backup.
/// </summary>
public sealed class BackupOptions
{
    public const string Section = "Backup";

    /// <summary>
    /// Desligado, os identificadores ficam só no banco. Serve ao stack local, que roda como
    /// produção mas não deve mandar nada para fora.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>O endereço da API, como https://s3.us-east-005.backblazeb2.com.</summary>
    public Uri? Endpoint { get; set; }

    /// <summary>A região, que aparece no endereço, como us-east-005.</summary>
    public string? Region { get; set; }

    public string? Bucket { get; set; }

    /// <summary>O identificador da chave (keyID).</summary>
    public string? KeyId { get; set; }

    /// <summary>A chave (applicationKey), um segredo, que só pode gravar arquivos.</summary>
    public string? Key { get; set; }

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(KeyId);

    public static bool IsValidName(string? value) =>
        value is { Length: > 0 and <= 63 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>Uma chave numa linha só: uma quebra de linha no .env não pode ir parar no cabeçalho.</summary>
    public static bool IsValidKey(string? value) =>
        value is { Length: > 0 and <= 200 } && value.All(c => c is > ' ' and <= '~');
}
