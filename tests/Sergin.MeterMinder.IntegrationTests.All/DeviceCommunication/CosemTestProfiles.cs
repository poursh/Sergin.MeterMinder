using Npgsql;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Bare rows of <c>dc.device_profile</c> for the tests of the claim, which joins the request to its profile and to the profile of
/// its gateway. They name no DeviceManagement device, so dispose deletes them again.
/// </summary>
internal sealed class CosemTestProfiles : IAsyncDisposable
{
    private readonly List<Guid> inserted = [];

    /// <summary>A profile named <paramref name="name"/> under <paramref name="gatewayDevice"/> (none when null); answers its device's id.</summary>
    public async Task<Guid> InsertAsync(Guid profile, string name, Guid? gatewayDevice = null)
    {
        var device = Guid.CreateVersion7();
        inserted.Add(profile);
        await ExecuteAsync(
            """
            INSERT INTO dc.device_profile (id, device_id, logical_device_name, gateway_device_id, status, created_at_utc, created_by, row_version)
            VALUES (@id, @device, @name, @gateway, 'Pending', now(), @device, gen_random_uuid());
            """,
            ("id", profile), ("device", device), ("name", name), ("gateway", gatewayDevice));

        return device;
    }

    /// <summary>Registers the profile's device under a gateway, or takes it off one.</summary>
    public static Task SetGatewayAsync(Guid profile, Guid? gatewayDevice) => ExecuteAsync(
        "UPDATE dc.device_profile SET gateway_device_id = @gateway WHERE id = @id;", ("id", profile), ("gateway", gatewayDevice));

    public async ValueTask DisposeAsync()
        => await ExecuteAsync("DELETE FROM dc.device_profile WHERE id = ANY(@ids);", ("ids", inserted.ToArray()));

    private static async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        await using NpgsqlCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // The literals above.
        command.CommandText = sql;
#pragma warning restore CA2100
        foreach ((string name, object? value) in parameters)
        {
            command.Parameters.Add(value is null
                ? new NpgsqlParameter(name, NpgsqlTypes.NpgsqlDbType.Uuid) { Value = DBNull.Value }
                : new NpgsqlParameter(name, value));
        }

        await command.ExecuteNonQueryAsync();
    }
}
