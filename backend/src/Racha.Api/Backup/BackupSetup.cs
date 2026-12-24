namespace Racha.Api.Backup;

/// <summary>
/// Registra o envio dos identificadores das contas excluídas para fora do servidor. Sem a chave,
/// só o desenvolvimento segue; em produção a API não sobe, a não ser com o backup desligado de
/// propósito (Backup__Enabled=false).
/// </summary>
public static class BackupSetup
{
    public static IServiceCollection AddBackup(this IServiceCollection services, IHostEnvironment environment)
    {
        bool Skips(BackupOptions o) => !o.Enabled || (environment.IsDevelopment() && string.IsNullOrWhiteSpace(o.KeyId));

        services.AddOptions<BackupOptions>()
            .BindConfiguration(BackupOptions.Section)
            .Validate(
                o => Skips(o) || (BackupOptions.IsValidKey(o.KeyId) && BackupOptions.IsValidKey(o.Key)),
                "Falta a chave do Backblaze: defina Backup__KeyId e Backup__Key. Para não guardar nada fora do servidor, defina Backup__Enabled=false.")
            .Validate(
                o => Skips(o) || (BackupOptions.IsValidName(o.Bucket) && BackupOptions.IsValidName(o.Region)),
                "Falta o destino do backup: defina Backup__Bucket e Backup__Region (ex.: us-east-005).")
            .Validate(
                o => Skips(o) || (o.Endpoint is { IsAbsoluteUri: true } url && (url.Scheme == Uri.UriSchemeHttps || environment.IsDevelopment())),
                "Falta o endereço do backup, com https: defina Backup__Endpoint (ex.: https://s3.us-east-005.backblazeb2.com).")
            .ValidateOnStart();

        // Quem exclui a conta espera este envio, então o limite é curto: sem resposta, ele é
        // repetido depois. Sem os logs do HttpClient, que escreveriam o identificador da conta.
        services.AddHttpClient(DeletedAccountArchive.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(5))
            .RemoveAllLoggers();
        services.AddScoped<DeletedAccountArchive>();
        return services;
    }
}
