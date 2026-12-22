using Microsoft.EntityFrameworkCore;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastructure.Data.EFCore;

namespace Sergin.MeterMinder.IntegrationTests.All.Concurrency;

/// <summary>
/// A test-only module with one aggregate and one unique index: <see cref="Crate"/> with its <see cref="Crate.Code"/> unique
/// under <see cref="CodeIndexName"/>. Mapped into its own test_unique schema through the real AddModuleDbContext, so a save
/// runs through SerginDbContext and the host's interceptors.
/// </summary>
internal interface ITestUniqueDbContext : IDbContext;

internal interface ITestUniqueUnitOfWork : IUnitOfWork;

internal sealed class TestUniqueDbContext(DbContextOptions<TestUniqueDbContext> options)
    : SerginDbContext(options), ITestUniqueDbContext, ITestUniqueUnitOfWork
{
    public const string Schema = "test_unique";

    public const string CodeIndexName = "ux_crates_code";

    public DbSet<Crate> Crates => Set<Crate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Crate>(crate =>
        {
            crate.ToTable("crates");
            crate.HasKey(x => x.Id);
            crate.Property(x => x.Id).ValueGeneratedNever();
            crate.Property(x => x.Code);
            crate.HasIndex(x => x.Code).IsUnique().HasDatabaseName(CodeIndexName);
        });

        base.OnModelCreating(modelBuilder);
    }
}

internal sealed class Crate : AggregateRoot<Guid>
{
    private Crate()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public static Crate Create(string code) => new() { Id = Guid.CreateVersion7(), Code = code };
}
