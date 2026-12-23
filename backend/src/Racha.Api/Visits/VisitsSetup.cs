namespace Racha.Api.Visits;

public sealed class VisitsOptions
{
    public const string Section = "Visits";

    /// <summary>
    /// A pasta dos registros de acesso do Caddy sem o final do IP (no servidor, montada só para
    /// leitura). Vazia, a contagem fica desligada.
    /// </summary>
    public string? LogDirectory { get; set; }

    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(1);
}

/// <summary>Registra a contagem diária de visitas.</summary>
public static class VisitsSetup
{
    public static IServiceCollection AddVisits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<VisitsOptions>().Bind(configuration.GetSection(VisitsOptions.Section));
        services.AddScoped<VisitTotals>();
        services.AddSingleton<VisitTotalsJob>();
        services.AddHostedService(provider => provider.GetRequiredService<VisitTotalsJob>());
        return services;
    }
}
