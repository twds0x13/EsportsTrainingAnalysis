using EsportsTraining.Infrastructure.Health;
using EsportsTraining.Application.Accounts;
using EsportsTraining.Infrastructure.Accounts;
using EsportsTraining.Application.Training;
using EsportsTraining.Infrastructure.Database;
using EsportsTraining.Infrastructure.Training;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EsportsTraining.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("PostgreSQL")
            ?? throw new InvalidOperationException(
                "Connection string 'PostgreSQL' is not configured.");

        services.AddSingleton(NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<ITrainingConfigurationCatalog, ConfigurationCatalog>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITrainingSessionRepository, PostgreSqlTrainingSessionRepository>();
        services.AddScoped<IAccountRepository, PostgreSqlAccountRepository>();
        services.AddScoped<DatabaseInitializer>();
        services.AddHealthChecks()
            .AddCheck<PostgreSqlHealthCheck>("postgresql", tags: new[] { "ready" });

        return services;
    }
}
