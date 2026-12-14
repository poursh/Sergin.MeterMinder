using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>One stored COSEM request as the page reads it, with the requester's id still to be named.</summary>
public sealed record CosemRequestRow(
    Guid Id,
    string? CatalogEntry,
    CosemOperation Operation,
    int ClassId,
    string Obis,
    int Index,
    CosemRequestStatus Status,
    string? ResultCode,
    string? ResultXml,
    string? Error,
    Guid RequestedByUserId,
    DateTime RequestedAtUtc,
    DateTime? CompletedAtUtc,
    short? AccessSelector,
    string? AccessXml);
