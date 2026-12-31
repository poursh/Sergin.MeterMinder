using System.Reflection;
using Sergin.MeterMinder.DeviceCommunication;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations;
using Sergin.MeterMinder.DeviceManagement;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations;
using Sergin.Administration.Notifications;
using Sergin.Administration.Notifications.Application.Configurations;
using Sergin.Administration.Settings;
using Sergin.Administration.Settings.Application.Configurations;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.Administration.UserAccess;
using Sergin.Administration.UserAccess.Application.Configurations;

namespace Sergin.MeterMinder.IntegrationTests.All.Commands;

/// <summary>
/// Each module names its own .Application.Configurations assembly, distinct from its Application and
/// Contracts assemblies — the placement guard relies on the three being different.
/// </summary>
public sealed class ModuleConfigurationsAssemblyTests
{
    [Fact]
    public void DeviceManagement_NamesItsConfigurationsAssembly()
    {
        DeviceManagementModule module = new();

        Assert.Same(DeviceManagementApplicationConfigurationsAssemblyReference.Assembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ContractsAssembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ApplicationAssembly, module.ConfigurationsAssembly);
    }

    [Fact]
    public void UserAccess_NamesItsConfigurationsAssembly()
    {
        UserAccessModule module = new();

        Assert.Same(UserAccessApplicationConfigurationsAssemblyReference.Assembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ContractsAssembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ApplicationAssembly, module.ConfigurationsAssembly);
    }

    [Fact]
    public void Settings_NamesItsConfigurationsAssembly()
    {
        SettingsModule module = new();

        Assert.Same(SettingsApplicationConfigurationsAssemblyReference.Assembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ContractsAssembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ApplicationAssembly, module.ConfigurationsAssembly);
    }

    [Fact]
    public void Notifications_NamesItsConfigurationsAssembly()
    {
        NotificationsModule module = new();

        Assert.Same(NotificationsApplicationConfigurationsAssemblyReference.Assembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ContractsAssembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ApplicationAssembly, module.ConfigurationsAssembly);
    }

    [Fact]
    public void DeviceCommunication_NamesItsConfigurationsAssembly()
    {
        DeviceCommunicationModule module = new();

        Assert.Same(DeviceCommunicationApplicationConfigurationsAssemblyReference.Assembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ContractsAssembly, module.ConfigurationsAssembly);
        Assert.NotSame(module.ApplicationAssembly, module.ConfigurationsAssembly);
    }

    /// <summary>
    /// Application and Presentation reference .Application.Configurations for the permission definitions and the
    /// declared texts, so its public surface must stay the assembly marker plus static classes of
    /// <see cref="PermissionDefinition"/> properties and static classes of text declarations. A public configuration
    /// would otherwise be reachable from a handler or a page.
    /// </summary>
    [Fact]
    public void ConfigurationsAssemblies_ExportOnlyTheMarkerPermissionAndTextDefinitions()
    {
        Type[] markers =
        [
            typeof(DeviceManagementApplicationConfigurationsAssemblyReference),
            typeof(UserAccessApplicationConfigurationsAssemblyReference),
            typeof(SettingsApplicationConfigurationsAssemblyReference),
            typeof(NotificationsApplicationConfigurationsAssemblyReference),
            typeof(DeviceCommunicationApplicationConfigurationsAssemblyReference),
        ];

        string[] offenders =
        [
            .. markers
                .SelectMany(marker => marker.Assembly.GetExportedTypes())
                .Where(type => !markers.Contains(type) && !IsPermissionDefinitionHolder(type) && !IsTextDeclarationHolder(type) && !IsNotificationKindHolder(type))
                .Select(type => type.FullName!),
        ];

        Assert.Empty(offenders);
    }

    private static bool IsPermissionDefinitionHolder(Type type) =>
        type is { IsAbstract: true, IsSealed: true }
        && type.Name.EndsWith("Permissions", StringComparison.Ordinal)
        && type.GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .All(member => member switch
            {
                PropertyInfo property => property.PropertyType == typeof(PermissionDefinition),
                MethodInfo method => method.IsSpecialName,
                _ => false,
            });

    // A <Aggregate>Notifications class: the notification kinds the aggregate declares, nothing else.
    private static bool IsNotificationKindHolder(Type type) =>
        type is { IsAbstract: true, IsSealed: true }
        && type.Name.EndsWith("Notifications", StringComparison.Ordinal)
        && type.GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .All(member => member switch
            {
                PropertyInfo property => property.PropertyType == typeof(NotificationKind),
                MethodInfo method => method.IsSpecialName,
                _ => false,
            });

    // A <Name>Texts class: its category and the texts, fields and error title-and-detail pairs declared in it, nothing else.
    private static bool IsTextDeclarationHolder(Type type) =>
        type is { IsAbstract: true, IsSealed: true }
        && type.Name.EndsWith("Texts", StringComparison.Ordinal)
        && type.GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .All(member => member switch
            {
                FieldInfo field => field.IsInitOnly
                    && (field.FieldType == typeof(TextCategory) || field.FieldType == typeof(TextDefinition) || field.FieldType == typeof(FieldText)
                        || field.FieldType == typeof(ErrorTextPair)
                        || field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(EnumTexts<>)),
                _ => false,
            });
}
