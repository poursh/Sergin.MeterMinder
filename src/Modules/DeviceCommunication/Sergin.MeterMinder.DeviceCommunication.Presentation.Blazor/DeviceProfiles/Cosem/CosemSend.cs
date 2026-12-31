using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>What a form asks the page to send: the task's template (its id is the page's profile) and, when the person must confirm first, what they confirm.</summary>
/// <param name="Template">One of the three COSEM task commands; the page starts it on the device's profile.</param>
/// <param name="Confirm">The confirmation, already in the person's language; null to send without asking.</param>
public sealed record CosemSend(ITaskCommand Template, string? Confirm);
