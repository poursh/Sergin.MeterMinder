using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

/// <summary>A device password as stored: its ASCII bytes protected as a key's are, never the password itself.</summary>
internal sealed class DevicePasswordConverter(DeviceKeyProtector protector) : ValueConverter<DevicePassword, byte[]>(
    password => protector.Protect(Encoding.ASCII.GetBytes(password.Value)),
    stored => new DevicePassword(Encoding.ASCII.GetString(protector.Unprotect(stored))));
