using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;

/// <summary>
/// Keys the cached <see cref="DeviceCommunicationDbContext"/> model by the host's <see cref="DeviceProfiles.DeviceKeyProtector"/> as well as the
/// context type: the key columns' converter holds the protector, and EF shares a cached model across every host in a
/// process that configures the context alike (several test hosts in one run). Without this, a host would protect its keys
/// with whichever host built the model first, and fail once that host was disposed.
/// </summary>
internal sealed class DeviceCommunicationModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is DeviceCommunicationDbContext connector
            ? (context.GetType(), connector.KeyProtector, designTime)
            : (context.GetType(), designTime);
}
