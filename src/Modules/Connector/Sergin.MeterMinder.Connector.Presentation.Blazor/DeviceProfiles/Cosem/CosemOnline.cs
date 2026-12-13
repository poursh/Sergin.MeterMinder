using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>What the header says about the meter's connection.</summary>
internal enum CosemConnection
{
    /// <summary>Nothing recent tells: the header says nothing.</summary>
    Unknown,

    /// <summary>The meter answered within <see cref="CosemOnline.Window"/>, and nothing since says it went away.</summary>
    Online,

    /// <summary>The latest word on the meter is a request that expired: no Connector held a connection to it.</summary>
    Offline,
}

/// <summary>
/// Whether the meter is online, as far as <c>Hosts.All</c> can tell: it cannot see the Connector's sockets, so it reads the
/// latest evidence. The meter answered when its profile was last read (<c>LastReadAtUtc</c>) and when its latest finished
/// request succeeded or was refused by the meter (a result code is an answer). It was not connected when that request
/// expired. A request that failed without a result (the Connector stopped answering, the connection dropped) says nothing.
/// The newest evidence wins: an answer within <see cref="Window"/> is Online, an expiry is Offline, anything older is
/// Unknown.
/// </summary>
internal static class CosemOnline
{
    /// <summary>How long an answer counts as the meter being online.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public static CosemConnection Derive(DateTime? lastReadAtUtc, CosemRequestItem? latestFinished, DateTime nowUtc)
    {
        DateTime? answered = lastReadAtUtc;
        DateTime? missed = null;

        if (latestFinished is { } request)
        {
            DateTime at = request.CompletedAtUtc ?? request.RequestedAtUtc;

            if (request.Status == CosemRequestStatus.Succeeded || request is { Status: CosemRequestStatus.Failed, ResultCode: not null })
            {
                answered = answered is { } read && read > at ? read : at;
            }
            else if (request.Status == CosemRequestStatus.Expired)
            {
                missed = at;
            }
        }

        if (missed is { } miss && (answered is not { } seen || miss >= seen))
        {
            return CosemConnection.Offline;
        }

        return answered is { } last && nowUtc - last <= Window ? CosemConnection.Online : CosemConnection.Unknown;
    }
}
