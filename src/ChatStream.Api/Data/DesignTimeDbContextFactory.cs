using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ChatStream.Api.Data;

/// <summary>
/// Solo para las herramientas de EF Core (dotnet ef migrations add ...).
/// La cadena de conexión no se usa para generar migraciones; en ejecución la inyecta Aspire.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=chatstream_design")
            .Options;
        return new AppDbContext(options);
    }
}
