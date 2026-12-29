using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace FamilyFinance.Infrastructure.Persistence;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FamilyFinanceDbContext>
{
    public FamilyFinanceDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Path.Combine(Directory.GetCurrentDirectory(), "../FamilyFinance.API"))
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("Default")
            ?? "Host=localhost;Port=5433;Database=familyfinance;Username=familyfinance;Password=familyfinance";

        var options = new DbContextOptionsBuilder<FamilyFinanceDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new FamilyFinanceDbContext(options, new DesignTimeWorkspaceContext());
    }

    private sealed class DesignTimeWorkspaceContext : IWorkspaceContext
    {
        public Guid? WorkspaceId => null;
        public Guid? UserId => null;
        public WorkspaceRole? Role => null;
        public void Set(Guid workspaceId, Guid userId, WorkspaceRole role)
        {
        }
    }
}
