namespace Racha.Api.Pix;

public static class PixSetup
{
    public static IServiceCollection AddPix(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddOptions<PixOptions>()
            .BindConfiguration(PixOptions.Section)
            .Validate(
                o => (environment.IsDevelopment() && o.EncryptionKey is null) || PixOptions.IsValidKey(o.EncryptionKey),
                "Falta a chave que criptografa as chaves Pix: defina Pix__EncryptionKey com 32 bytes em base64 (gere com: openssl rand -base64 32).")
            .ValidateOnStart();
        services.AddSingleton<PixCrypto>();
        services.AddScoped<PixService>();
        return services;
    }
}
