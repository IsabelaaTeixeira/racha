using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Racha.Api.Accounts;

namespace Racha.Api.Groups;

/// <summary>Configuração dos rachas, lida da seção "Groups".</summary>
public sealed class GroupsOptions
{
    public const string Section = "Groups";

    /// <summary>A menor chave aceita, em caracteres.</summary>
    public const int MinKeyLength = 32;

    /// <summary>
    /// A chave secreta dos links de convite (pelo menos 32 caracteres; gere com
    /// "openssl rand -base64 48"). Obrigatória fora do desenvolvimento. Trocar a chave invalida
    /// todos os links de convite.
    /// </summary>
    public string? InviteKey { get; set; }
}

/// <summary>
/// Os links de convite. Qualquer pessoa do racha precisa poder copiar o link de novo, mas o
/// banco não guarda o link: guarda só o hash dele, como nas sessões. O link é recalculado com
/// uma chave que fica na configuração, fora do banco. Assim, quem lesse o banco não
/// conseguiria entrar em nenhum racha. Gerar um link novo troca a versão, e o antigo para de
/// valer.
/// </summary>
public sealed class InviteLinks(IOptions<GroupsOptions> options, IOptions<AccountsOptions> accounts, IHostEnvironment environment)
{
    // Só no desenvolvimento, sem chave configurada: uma chave fixa que não vale em nenhum outro lugar
    private const string DevelopmentKey = "racha-desenvolvimento-convites-nunca-use-em-producao";

    private const int TokenBytes = 16;

    private byte[] Key => Encoding.UTF8.GetBytes(
        options.Value.InviteKey ?? (environment.IsDevelopment() ? DevelopmentKey : throw new InvalidOperationException("Falta Groups__InviteKey")));

    /// <summary>O código do link: 128 bits tirados de um HMAC do racha e da versão do link.</summary>
    public string Token(Guid groupId, int version) => Token("convite", groupId, version);

    // O mesmo jeito serve ao link de consulta (M5), com outro rótulo: um código nunca vale pelo outro
    private string Token(string label, Guid groupId, int version)
    {
        var mac = HMACSHA256.HashData(Key, Encoding.UTF8.GetBytes($"{label}:{groupId:N}:{version}"));
        return WebEncoders.Base64UrlEncode(mac, 0, TokenBytes);
    }

    /// <summary>O link de consulta, só de leitura, para quem não tem conta (/r/código).</summary>
    public Uri ViewUrl(Guid groupId, int version) => new(accounts.Value.PublicUrl!, $"/r/{Token("consulta", groupId, version)}");

    public byte[] ViewHash(Guid groupId, int version) =>
        SHA256.HashData(WebEncoders.Base64UrlDecode(Token("consulta", groupId, version)));

    public Uri Url(Guid groupId, int version) => new(accounts.Value.PublicUrl!, $"/c/{Token(groupId, version)}");

    /// <summary>O hash que o banco guarda para achar o racha de um link.</summary>
    public byte[] Hash(Guid groupId, int version) => SHA256.HashData(WebEncoders.Base64UrlDecode(Token(groupId, version)));

    /// <summary>Troca o convite do racha: o antigo para de valer quando a mudança for salva.</summary>
    public void ReplaceInvite(Group group)
    {
        group.InviteVersion++;
        group.InviteTokenHash = Hash(group.Id, group.InviteVersion);
    }

    /// <summary>Troca o link de consulta do racha, do mesmo jeito.</summary>
    public void ReplaceView(Group group)
    {
        group.LinkVersion++;
        group.LinkTokenHash = ViewHash(group.Id, group.LinkVersion);
    }

    /// <summary>O hash de um código que chegou num link, ou null se não tiver o formato de um código.</summary>
    public static byte[]? HashOf(string? token)
    {
        if (token is null || token.Length != 22)
        {
            return null;
        }
        try
        {
            var bytes = WebEncoders.Base64UrlDecode(token);
            return bytes.Length == TokenBytes ? SHA256.HashData(bytes) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

public static class GroupsSetup
{
    public static IServiceCollection AddGroups(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddOptions<GroupsOptions>()
            .BindConfiguration(GroupsOptions.Section)
            .Validate(
                o => (environment.IsDevelopment() && o.InviteKey is null) || o.InviteKey is { Length: >= GroupsOptions.MinKeyLength },
                "Falta a chave dos links de convite: defina Groups__InviteKey com pelo menos 32 caracteres (gere com: openssl rand -base64 48).")
            .ValidateOnStart();
        services.AddSingleton<InviteLinks>();
        services.AddScoped<GroupService>();
        services.AddScoped<Expenses.ExpenseService>();
        services.AddScoped<Settling.SettlementService>();
        services.AddScoped<Tabs.TabService>();
        services.AddScoped<Sharing.ViewLinkService>();
        return services;
    }
}
