using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>What one COSEM request sends: the object, the attribute or method, and the value.</summary>
internal sealed record CosemTarget(CosemOperation Operation, ushort ClassId, string Obis, byte Index, string? CatalogEntry, string? ValueXml, byte? AccessSelector = null, string? AccessXml = null, bool ValueIsProtected = false);

/// <summary>
/// The one shape of the three COSEM task handlers: queue a request row for the current run item, then wait until the
/// Connector (or this runner) gives it a final status, and answer with it.
/// <list type="number">
/// <item>Queue: the row is written with <c>pg_notify('dc_cosem_request')</c>. A retried run item finds the row its first
/// attempt wrote and waits for it; nothing is queued or sent again.</item>
/// <item>Wait: on the result signal or every <see cref="CosemOptions.PollSeconds"/>, whichever comes first, keep the task
/// alive and re-read the row. The signal is subscribed once, before the first read, so a result between a read and the
/// next wait is not missed; the poll covers a notification lost on the wire.</item>
/// <item>Pending past <see cref="CosemOptions.UnclaimedSeconds"/> since it was queued or last seen by a Connector that
/// reaches the meter's gateway, measured in SQL on the database's clock
/// (<see cref="ICosemRequestStore.TryExpireUnclaimedAsync"/>): <c>pending → expired</c>, "not connected" (the meter, or its gateway). If a
/// Connector claimed it meanwhile, the update changes nothing and the wait goes on.</item>
/// <item>Claimed past the connection profile's response timeout plus <see cref="CosemOptions.ClaimedGraceSeconds"/> since the
/// claim, measured in SQL on the database's clock (<see cref="ICosemRequestStore.TryFailSilentAsync"/>; a claim with no stamp
/// is measured from when the runner first sees it): <c>claimed → failed</c>, "the Connector stopped answering". A late
/// Connector write expects <c>claimed</c> and is ignored. A retry that finds the row already failed this way answers
/// <c>Cosem.RequestFailed</c>.</item>
/// <item>Final: succeeded is a success; failed or expired is a final <see cref="ErrorType.Failure"/> (never Unexpected, which the
/// engine retries) whose metadata names the translated text.</item>
/// <item>Cancelled: <c>pending → cancelled</c>, and the cancellation goes on to the engine. A claimed request cannot be
/// recalled from the meter; it finishes on its own.</item>
/// </list>
/// </summary>
internal sealed class CosemRequestRunner(
    ICosemRequestStore store,
    ICosemResultSignal signal,
    ITaskProgress progress,
    IRunItemContext runItem,
    IUserContext user,
    IDateTimeProvider clock,
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    IDeviceRepository copies,
    DeviceStandardRegistry standards,
    CosemLimitsReader limitsReader,
    IOptions<CosemOptions> options)
{
    /// <summary>What <see cref="CosemValueKind.HesTimeNow"/> stores as the value: the Connector puts its own UTC time there when it sends.</summary>
    public const string HesTimeNowMarker = CosemData.HesTimeNowMarker;

    /// <summary>
    /// Takes over the row of the current run item if an earlier attempt wrote one; otherwise drafts the request with
    /// <paramref name="target"/>, which picks it from the profile's catalog, and runs it.
    /// </summary>
    public async Task<ErrorOr<Success>> RunAsync(
        DeviceProfileId id, Func<CosemCatalog, ErrorOr<CosemTarget>> target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(target);

        // Before the profile is read: a retry waits for the request already sent, whatever the profile became since.
        if (await store.FindByRunItemAsync(RunItemId, cancellationToken) is { } existing)
        {
            return await WaitAsync(existing, await limitsReader.ReadAsync(existing.DeviceProfileId, cancellationToken), cancellationToken);
        }

        ErrorOr<CosemRequest> draft = await DraftAsync(id, target, cancellationToken);

        return draft.IsError ? draft.Errors : await RunAsync(draft.Value, cancellationToken);
    }

    /// <summary>Queues <paramref name="draft"/> for the current run item (or finds the row already queued for it) and waits for its result.</summary>
    public async Task<ErrorOr<Success>> RunAsync(CosemRequest draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);

        CosemLimits limits = await limitsReader.ReadAsync(draft.DeviceProfileId, cancellationToken);
        ErrorOr<CosemRequest> queued = await store.QueueAsync(draft, limits, cancellationToken);

        if (queued.IsError)
        {
            return queued.FirstError.Code switch
            {
                CosemErrorCodes.RequestInProgress => Failure(CosemErrorCodes.RequestInProgress, DeviceProfileTexts.RequestInProgress),
                CosemErrorCodes.RunItemNotFound => Failure(CosemErrorCodes.RunItemNotFound, DeviceProfileTexts.RunItemNotFound),
                _ => queued.Errors,
            };
        }

        return await WaitAsync(queued.Value, limits, cancellationToken);
    }

    private Guid RunItemId => runItem.RunItemId
        ?? throw new InvalidOperationException("A COSEM request runs only as a task run item.");

    /// <summary>The row for the current run item, from the live profile's name and device, or ProfileNotReady when it has no name or is gone.</summary>
    private async Task<ErrorOr<CosemRequest>> DraftAsync(
        DeviceProfileId id, Func<CosemCatalog, ErrorOr<CosemTarget>> pick, CancellationToken cancellationToken)
    {
        if (await profiles.GetAsync(id, cancellationToken) is not { LogicalDeviceName: { } name } profile)
        {
            return Failure(CosemErrorCodes.ProfileNotReady, DeviceProfileTexts.ProfileNotReady);
        }

        DeviceModelProfile? model = profile.DeviceModelId is { } modelId
            ? await modelProfiles.GetByModelAsync(modelId, cancellationToken)
            : null;

        ErrorOr<CosemTarget> target = pick(await copies.CatalogForAsync(standards, profile.DeviceModelId, model, cancellationToken));
        if (target.IsError)
        {
            return target.Errors;
        }

        CosemTarget t = target.Value;

        // The run comes from the item when the row is written; the draft carries none. The store stamps the request time
        // with the database's now(), so the host's clock here is only the draft's.
        return CosemRequest.Queue(
            profile.Id,
            profile.DeviceId.Value,
            name.Value,
            taskRunId: Guid.Empty,
            RunItemId,
            t.Operation,
            t.ClassId,
            t.Obis,
            t.Index,
            t.CatalogEntry,
            t.ValueXml,
            user.Id.Value,
            clock.UtcNow,
            t.AccessSelector,
            t.AccessXml,
            t.ValueIsProtected);
    }

    private async Task<ErrorOr<Success>> WaitAsync(CosemRequest request, CosemLimits limits, CancellationToken cancellationToken)
    {
        var poll = TimeSpan.FromSeconds(options.Value.PollSeconds);
        Guid id = request.Id;

        // Subscribed once, before the first read: a result that lands between a read and the next wait still wakes the
        // wait (the semaphore keeps the count), so only a notification lost on the wire is left to the poll.
        using var woken = new SemaphoreSlim(0);
        using IDisposable subscription = signal.Subscribe(result =>
        {
            if (result == id)
            {
                woken.Release();
            }
        });

        try
        {
            CosemRequest row = await ReloadAsync(id, cancellationToken);

            while (true)
            {
                // Both windows are measured in SQL on the database's clock: the host's clock is never compared with a stamp.
                if (row.Status is CosemRequestStatus.Pending
                    && await store.TryExpireUnclaimedAsync(id, limits.Unclaimed, cancellationToken))
                {
                    // Expired now; the update changes nothing if a Connector claimed it meanwhile.
                    row = await ReloadAsync(id, cancellationToken);
                    continue;
                }

                if (row.Status is CosemRequestStatus.Claimed
                    && await store.TryFailSilentAsync(id, limits.Silent, DeviceProfileTexts.ConnectorSilent.Detail.Default, cancellationToken))
                {
                    return Failure(CosemErrorCodes.ConnectorSilent, DeviceProfileTexts.ConnectorSilent);
                }

                if (row.Status is not (CosemRequestStatus.Pending or CosemRequestStatus.Claimed))
                {
                    return Outcome(row);
                }

                await woken.WaitAsync(poll, cancellationToken);
                await progress.KeepAliveAsync(cancellationToken);
                row = await ReloadAsync(id, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Not with the cancelled token: the update must still run. Changes nothing once a Connector claimed the row.
            await store.TryTransitionAsync(id, CosemRequestStatus.Pending, CosemRequestStatus.Cancelled, error: null, CancellationToken.None);
            throw;
        }
    }

    private async Task<CosemRequest> ReloadAsync(Guid id, CancellationToken cancellationToken)
        => await store.GetAsync(id, cancellationToken)
            ?? throw new InvalidOperationException($"The COSEM request {id} is gone.");

    private static ErrorOr<Success> Outcome(CosemRequest row) => row.Status switch
    {
        CosemRequestStatus.Succeeded => Result.Success,
        CosemRequestStatus.Failed when row.ResultCode is { } resultCode => Error.Failure(
            CosemErrorCodes.DeviceAnswered,
            resultCode,
            ErrorText.Of(DeviceProfileTexts.DeviceAnswered.Detail.Key.Value, Arguments("ResultCode", resultCode))),
        CosemRequestStatus.Expired when row.Error == DeviceProfileTexts.GatewayNotConnected.Detail.Default =>
            Failure(CosemErrorCodes.GatewayNotConnected, DeviceProfileTexts.GatewayNotConnected),
        CosemRequestStatus.Expired => Failure(CosemErrorCodes.NotConnected, DeviceProfileTexts.NotConnected),
        _ => Error.Failure(
            CosemErrorCodes.RequestFailed,
            row.Error ?? row.Status.ToString(),
            ErrorText.Of(DeviceProfileTexts.RequestFailed.Detail.Key.Value, Arguments("Error", row.Error ?? row.Status.ToString()))),
    };

    /// <summary>A final failure whose description is the text's English default and whose metadata names it, so it is shown translated.</summary>
    internal static Error Failure(string code, ErrorTextPair text)
        => Error.Failure(code, text.Detail.Default, ErrorText.Of(text.Detail.Key.Value));

    private static Dictionary<string, object?> Arguments(string name, string value)
        => new(StringComparer.Ordinal) { [name] = value };
}
