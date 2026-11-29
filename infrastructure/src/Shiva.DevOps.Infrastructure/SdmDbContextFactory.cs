using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Shiva.DevOps.Infrastructure;

/// <summary>Design-time factory for dotnet-ef. Uses SDM_MIGRATIONS_CONNECTION; no credentials are stored in source.</summary>
public sealed class SdmDbContextFactory : IDesignTimeDbContextFactory<SdmDbContext>
{
    public SdmDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("SDM_MIGRATIONS_CONNECTION")
            ?? "Host=127.0.0.1;Database=sdm_design;Username=sdm_design"; // design-time model only; never connects
        var options = new DbContextOptionsBuilder<SdmDbContext>()
            .UseNpgsql(connection, n => n.MigrationsHistoryTable("__ef_migrations_history", SdmDbContext.Schema))
            .Options;
        return new SdmDbContext(options);
    }
}
