using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;

/// <summary>The profile of a DeviceManagement device model, by DeviceManagement's id for it. Versioned with the model profile's version.</summary>
public sealed record GetDeviceModelProfileByModelIdQueryCommand(Guid DmDeviceModelId) : IQuery<DeviceModelConnectionResponse>, ICollectionTarget<DeviceModelProfile>;
