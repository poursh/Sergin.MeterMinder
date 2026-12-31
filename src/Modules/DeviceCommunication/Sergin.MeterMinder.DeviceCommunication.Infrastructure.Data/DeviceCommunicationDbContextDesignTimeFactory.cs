using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore.Migrations;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;

internal sealed class DeviceCommunicationDbContextDesignTimeFactory() : IDesignTimeDbContextFactory<DeviceCommunicationDbContext>
{
    public DeviceCommunicationDbContext CreateDbContext(string[] args)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.Development.json", false, false)
            .Build();

        string connectionString = configuration.GetSection("Sergin").GetConnectionString("Database");

        var optionBuilder = new DbContextOptionsBuilder<DeviceCommunicationDbContext>();

        optionBuilder
            .UseNpgsql(connectionString,
                    sqlOptions => sqlOptions
                    .MigrationsHistoryTable(HistoryRepository.DefaultTableName, DeviceCommunicationDbContext.Schema))
            .UseSnakeCaseNamingConvention();

        // Design time only builds the model, which needs a protector for the key columns' converter but never protects anything.
        return new DeviceCommunicationDbContext(optionBuilder.Options, new DeviceKeyProtector(new EphemeralDataProtectionProvider()));
    }
}
