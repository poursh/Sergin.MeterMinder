using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>One COSEM request as the page shows it.</summary>
/// <param name="CatalogEntry">The catalog key; null for a free-form request.</param>
/// <param name="ResultCode">The meter's error result name; null on success or before an answer.</param>
/// <param name="ResultXml">The data element the meter answered with, bare (no <c>Data</c> wrapper); null without data.</param>
/// <param name="Error">Why the request failed or expired, as the Connector or the task wrote it.</param>
/// <param name="Selection">The part of a profile buffer the request read; null for a plain Get or a selection that cannot be read.</param>
/// <param name="MeterSelection">The meter and the time range the request read; null for any other request.</param>
/// <param name="RequestedBy">The display name of the person who sent it.</param>
public sealed record CosemRequestItem(
    Guid Id,
    string? CatalogEntry,
    CosemOperation Operation,
    ushort ClassId,
    string Obis,
    byte Index,
    CosemRequestStatus Status,
    string? ResultCode,
    string? ResultXml,
    string? Error,
    string RequestedBy,
    DateTime RequestedAtUtc,
    DateTime? CompletedAtUtc,
    CosemSelection? Selection,
    CosemMeterSelection? MeterSelection = null);
