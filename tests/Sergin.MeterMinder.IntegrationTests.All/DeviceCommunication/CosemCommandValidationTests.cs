using System.Security.Cryptography;
using ErrorOr;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The three COSEM task commands are refused at the click, before a run is written: an unknown catalog entry, an entry the
/// command does not allow, a value that does not fit, a free-form request that is not well formed, a Pending profile, a
/// device out of the caller's reach in DeviceManagement, a missing permission, and a second request while one is unfinished.
/// A retried run item whose request row exists skips every check.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemCommandValidationTests(SerginWebApiFactory<Program> factory)
{
    private const string ClockGet = "clock.time.get";
    private const string ClockSet = "clock.time.set";
    private const string ClockSetNow = "clock.time.set-now";

    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Read_with_write_entry_is_WrongOperation()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new ReadCosemObjectCommand(Target, ClockSetNow), profile);

        AssertRefused(started, CosemErrorCodes.WrongOperation);
    }

    [Fact]
    public async Task Write_with_read_entry_is_WrongOperation()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, ClockGet, null), profile);

        AssertRefused(started, CosemErrorCodes.WrongOperation);
    }

    [Fact]
    public async Task Unknown_entry_is_UnknownEntry()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new ReadCosemObjectCommand(Target, "no.such.entry"), profile);

        AssertRefused(started, CosemErrorCodes.UnknownEntry);
    }

    [Fact]
    public async Task Gateway_is_refused_a_disconnect()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await new DeviceProfileCommandTests(factory).ExecuteAsync(
            "UPDATE dc.device_model SET kind = 'gateway' WHERE device_model_id = (SELECT device_model_id FROM dc.device_profile WHERE id = @profile);",
            ("profile", profile));

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, "disconnect.remote-disconnect", null), profile);

        AssertRefused(started, CosemErrorCodes.UnknownEntry);
    }

    [Fact]
    public async Task Write_clock_set_without_value_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, ClockSet, null), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Clock));
    }

    [Fact]
    public async Task Write_clock_deviation_841_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        var value = new CosemClockValue(new DateTime(2026, 12, 13, 14, 12, 3, DateTimeKind.Unspecified), 841);

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, ClockSet, value), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Clock));
    }

    [Fact]
    public async Task Write_value_for_entry_without_one_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        var value = new CosemClockValue(new DateTime(2026, 12, 13, 14, 12, 3, DateTimeKind.Unspecified), -210);

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, ClockSetNow, value), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Clock));
    }

    [Fact]
    public async Task Typed_value_required_for_time_zone()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, "clock.time-zone.set", null), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Value));
    }

    [Fact]
    public async Task Unparsable_typed_value_names_its_data_type()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, "clock.time-zone.set", null, "abc"), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Value));
        string message = started.Errors.First(e => e.Code == nameof(WriteCosemObjectCommand.Value)).Description;
        Assert.Contains("long", message, StringComparison.Ordinal);
        Assert.DoesNotContain('{', message);
    }

    [Fact]
    public async Task Value_refused_for_clock_set_now()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, ClockSetNow, null, "5"), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Value));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("blank")]
    [InlineData("another")]
    [InlineData("lower-case")]
    public async Task Strong_entry_needs_the_exact_name(string typed)
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        string? name = typed switch
        {
            "none" => null,
            "blank" => " ",
            "another" => "GCED90000005",
#pragma warning disable CA1308 // the other case is the point
            _ => number.ToLowerInvariant(),
#pragma warning restore CA1308
        };

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, "goldcard.reboot", null, null, name), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.ConfirmedName));
        Assert.Contains(number, started.FirstError.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Strong_entry_with_the_exact_name_is_accepted()
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, "goldcard.reboot", null, null, number), profile);

        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
    }

    [Fact]
    public async Task Name_is_ignored_for_an_entry_that_is_not_strong()
    {
        (Guid profile, _) = await new GoldcardCosemTests(factory).ReadyDcuAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            new WriteCosemObjectCommand(Target, "goldcard.heartbeat.set", null, "\"60\"", "another"), profile);

        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
    }

    // An absent value must never clear a setting: an empty one is entered as "".
    [Theory]
    [InlineData("goldcard.hes-port.set", "4059 or so")]
    [InlineData("goldcard.hes-port.set", "\"0\"")]
    [InlineData("goldcard.hes-port.set", "{\"a\":\"1\",\"a\":\"2\"}")]
    [InlineData("goldcard.apn.set", null)]
    [InlineData("goldcard.apn.set", "null")]
    [InlineData("goldcard.reboot", "\"1\"")]
    public async Task Shaped_value_that_does_not_fit_is_invalid(string entry, string? value)
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new WriteCosemObjectCommand(Target, entry, null, value, number), profile);

        AssertRefused(started, nameof(WriteCosemObjectCommand.Value));
        Assert.DoesNotContain('{', started.FirstError.Description);
    }

    [Fact]
    public async Task Free_form_get_with_value_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            FreeForm(CosemOperation.Get, "0-0:1.0.0.255", "<Int8 Value=\"00\" />"), profile);

        AssertRefused(started, nameof(SendCosemRequestCommand.ValueXml));
    }

    [Fact]
    public async Task Free_form_set_without_value_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(FreeForm(CosemOperation.Set, "0-0:1.0.0.255", null), profile);

        AssertRefused(started, nameof(SendCosemRequestCommand.ValueXml));
    }

    [Fact]
    public async Task Free_form_bad_obis_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(FreeForm(CosemOperation.Get, "0-0:1.0.0", null), profile);

        AssertRefused(started, nameof(SendCosemRequestCommand.Obis));
    }

    [Fact]
    public async Task Free_form_two_root_xml_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            FreeForm(CosemOperation.Action, "0-0:96.3.10.255", "<Int8 Value=\"00\" /><Int8 Value=\"01\" />"), profile);

        AssertRefused(started, nameof(SendCosemRequestCommand.ValueXml));
    }

    [Fact]
    public async Task Free_form_index_zero_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            new SendCosemRequestCommand(Target, CosemOperation.Get, 8, "0-0:1.0.0.255", 0, null), profile);

        AssertRefused(started, nameof(SendCosemRequestCommand.Index));
    }

    [Fact]
    public async Task Pending_profile_is_ProfileNotReady()
    {
        (Guid profile, _) = await ProfileOnDeviceAsync(AuthorizationScope.RootId);

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        AssertRefused(started, CosemErrorCodes.ProfileNotReady);
    }

    [Fact]
    public async Task Device_out_of_scope_is_refused()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid inReach, _) = await ReadyProfileAsync(tree.Feeder1);
        (Guid outOfReach, _) = await ReadyProfileAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, DeviceProfilePermissions.CosemRead.Permission, RbacScenario.Read);

        ErrorOr<TaskRunStartedResponse> refused =
            await StartAsync(new ReadCosemObjectCommand(Target, "no.such.entry"), outOfReach, caller, tree.North);
        ErrorOr<TaskRunStartedResponse> reached =
            await StartAsync(new ReadCosemObjectCommand(Target, "no.such.entry"), inReach, caller, tree.North);

        // Out of reach reads as a profile that does not exist, before anything about the request is judged: a validation
        // error on Id, the way the task start refuses any record outside the caller's reach.
        Assert.True(refused.IsError);
        Error error = Assert.Single(refused.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(ReadCosemObjectCommand.Id), error.Code);
        AssertRefused(reached, CosemErrorCodes.UnknownEntry);
    }

    [Fact]
    public async Task Without_cosem_read_permission_is_forbidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<TaskRunStartedResponse> started =
            await StartAsync(new ReadCosemObjectCommand(Target, ClockGet), profile, caller, tree.North);

        Assert.True(started.IsError);
        Assert.Equal(ErrorType.Forbidden, started.FirstError.Type);
    }

    [Fact]
    public async Task Read_attribute_of_unlisted_object_is_accepted()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new ReadCosemAttributeCommand(Target, 1, "0-0:96.1.0.255", 2), profile);

        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
    }

    [Fact]
    public async Task Read_object_list_refused_without_cosem_read()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemWrite.Permission);

        ErrorOr<TaskRunStartedResponse> started =
            await StartAsync(new ReadCosemObjectListCommand(Target), profile, caller, tree.North);

        Assert.True(started.IsError);
        Assert.Equal(ErrorType.Forbidden, started.FirstError.Type);
    }

    private static readonly DateTime SelectionFrom = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("range", null)]
    [InlineData("entries", null)]
    [InlineData("buffer-without-selection", CosemErrorCodes.NeedsSelectiveAccess)]
    [InlineData("clock-with-range", CosemErrorCodes.SelectionNotAllowed)]
    [InlineData("from-equals-to", CosemErrorCodes.SelectionInvalid)]
    [InlineData("range-32-days", CosemErrorCodes.SelectionInvalid)]
    [InlineData("entries-1-to-1001", CosemErrorCodes.SelectionInvalid)]
    [InlineData("entry-zero", CosemErrorCodes.SelectionInvalid)]
    [InlineData("both-pairs", CosemErrorCodes.SelectionInvalid)]
    public async Task Read_attribute_with_a_selection_is_checked(string shape, string? refusedWith)
    {
        (Guid profile, _) = await ReadyProfileAsync();
        const string Buffer = "1-0:99.1.0.255";
        ReadCosemAttributeCommand command = shape switch
        {
            "range" => new(Target, 7, Buffer, 2, CosemSelection.ByRange(SelectionFrom, SelectionFrom.AddDays(CosemAccessSelection.MaxRangeDays))),
            "entries" => new(Target, 7, Buffer, 2, CosemSelection.ByEntry(1, CosemAccessSelection.MaxEntries)),
            "buffer-without-selection" => new(Target, 7, Buffer, 2),
            "clock-with-range" => new(Target, 8, "0-0:1.0.0.255", 2, CosemSelection.ByRange(SelectionFrom, SelectionFrom.AddDays(1))),
            "from-equals-to" => new(Target, 7, Buffer, 2, CosemSelection.ByRange(SelectionFrom, SelectionFrom)),
            "range-32-days" => new(Target, 7, Buffer, 2, CosemSelection.ByRange(SelectionFrom, SelectionFrom.AddDays(CosemAccessSelection.MaxRangeDays + 1))),
            "entries-1-to-1001" => new(Target, 7, Buffer, 2, CosemSelection.ByEntry(1, CosemAccessSelection.MaxEntries + 1)),
            "entry-zero" => new(Target, 7, Buffer, 2, CosemSelection.ByEntry(0, 5)),
            "both-pairs" => new(Target, 7, Buffer, 2, new CosemSelection(SelectionFrom, SelectionFrom.AddDays(1), 1, 5)),
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(command, profile);

        if (refusedWith is null)
        {
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
        }
        else
        {
            AssertRefused(started, refusedWith);
        }
    }

    private static readonly DateTime MeterFrom = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified);

    // Rows a DCU stores for its meters: by meter and date, and by nothing else.
    [Theory]
    [InlineData("31-days", null)]
    [InlineData("32-characters", null)]
    [InlineData("plain", CosemErrorCodes.NeedsMeterSelection)]
    [InlineData("entries", CosemErrorCodes.NeedsMeterSelection)]
    [InlineData("range", CosemErrorCodes.NeedsMeterSelection)]
    [InlineData("both", CosemErrorCodes.SelectionInvalid)]
    [InlineData("from-equals-to", CosemErrorCodes.SelectionInvalid)]
    [InlineData("over-31-days", CosemErrorCodes.SelectionInvalid)]
    [InlineData("no-meter", CosemErrorCodes.SelectionInvalid)]
    [InlineData("33-characters", CosemErrorCodes.SelectionInvalid)]
    [InlineData("not-ascii", CosemErrorCodes.SelectionInvalid)]
    [InlineData("control-character", CosemErrorCodes.SelectionInvalid)]
    public async Task Read_by_meter_is_checked(string shape, string? refusedWith)
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using WebApplicationFactory<Program> host = ByMeterHost();
        var plain = new ReadCosemAttributeCommand(Target, 7, ByMeterStandard.Buffer, 2);
        var good = new CosemMeterSelection("64601013", MeterFrom, MeterFrom.AddDays(1));
        var entries = CosemSelection.ByEntry(1, 5);
        ReadCosemAttributeCommand command = shape switch
        {
            "31-days" => plain with { MeterSelection = good with { To = MeterFrom.AddDays(31) } },
            "32-characters" => plain with { MeterSelection = good with { MeterNumber = new string('1', 32) } },
            "plain" => plain,
            "entries" => plain with { Selection = entries },
            "range" => plain with { Selection = CosemSelection.ByRange(SelectionFrom, SelectionFrom.AddDays(1)) },
            "both" => plain with { Selection = entries, MeterSelection = good },
            "from-equals-to" => plain with { MeterSelection = good with { To = MeterFrom } },
            "over-31-days" => plain with { MeterSelection = good with { To = MeterFrom.AddDays(31).AddSeconds(1) } },
            "no-meter" => plain with { MeterSelection = good with { MeterNumber = " " } },
            "33-characters" => plain with { MeterSelection = good with { MeterNumber = new string('1', 33) } },
            "not-ascii" => plain with { MeterSelection = good with { MeterNumber = "۶۴۶" } },
            "control-character" => plain with { MeterSelection = good with { MeterNumber = "64\n6" } },
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(command, profile, host: host);

        if (refusedWith is null)
        {
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
        }
        else
        {
            AssertRefused(started, refusedWith);
        }
    }

    [Theory]
    [InlineData(7, "1-0:99.1.0.255")]
    [InlineData(8, "0-0:1.0.0.255")]
    public async Task Read_by_meter_of_another_attribute_is_refused(int classId, string obis)
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            new ReadCosemAttributeCommand(Target, (ushort)classId, obis, 2, MeterSelection: new CosemMeterSelection("64601013", MeterFrom, MeterFrom.AddDays(1))),
            profile);

        AssertRefused(started, CosemErrorCodes.SelectionNotAllowed);
    }

    [Fact]
    public async Task Read_object_list_for_generic_profile_is_accepted()
    {
        (Guid profile, _) = await ReadyProfileAsync(standard: DeviceStandardCode.Generic);

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new ReadCosemObjectListCommand(Target), profile);

        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
    }

    [Fact]
    public async Task Read_attribute_refuses_profile_buffer()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(new ReadCosemAttributeCommand(Target, 7, "1-0:99.1.0.255", 2), profile);

        AssertRefused(started, CosemErrorCodes.NeedsSelectiveAccess);
    }

    [Fact]
    public async Task Read_attribute_refused_without_cosem_read()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemWrite.Permission);

        ErrorOr<TaskRunStartedResponse> started =
            await StartAsync(new ReadCosemAttributeCommand(Target, 8, "0-0:1.0.0.255", 3), profile, caller, tree.North);

        Assert.True(started.IsError);
        Assert.Equal(ErrorType.Forbidden, started.FirstError.Type);
    }

    [Fact]
    public async Task Read_permission_cannot_start_write()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        ErrorOr<TaskRunStartedResponse> write =
            await StartAsync(new WriteCosemObjectCommand(Target, ClockSetNow, null), profile, caller, tree.North);
        ErrorOr<TaskRunStartedResponse> freeForm =
            await StartAsync(FreeForm(CosemOperation.Get, "0-0:1.0.0.255", null), profile, caller, tree.North);

        Assert.True(write.IsError);
        Assert.Equal(ErrorType.Forbidden, write.FirstError.Type);
        Assert.True(freeForm.IsError);
        Assert.Equal(ErrorType.Forbidden, freeForm.FirstError.Type);
    }

    // I-2: the COSEM rights are checked on the current scope, the one DeviceManagement's read reaches the device through. A
    // right granted on another scope (South) does not let the caller act on a North device, though the pipeline's own check
    // (an unscoped profile: any scope passes) lets it through.
    [Fact]
    public async Task Cosem_right_held_only_on_another_scope_is_refused()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid elsewhere = await tree.CreateRoleAsync(
            tree.South,
            $"cosem-{Guid.CreateVersion7():N}"[..20],
            inheritable: true,
            DeviceProfilePermissions.CosemRead.Permission,
            DeviceProfilePermissions.CosemWrite.Permission,
            DeviceProfilePermissions.CosemFreeForm.Permission);
        Assert.False((await tree.AssignAsync(caller.Id.Value, elsewhere, tree.South, includeSubtree: true)).IsError);

        ErrorOr<TaskRunStartedResponse> read =
            await StartAsync(new ReadCosemObjectCommand(Target, ClockGet), profile, caller, tree.North);
        ErrorOr<TaskRunStartedResponse> write =
            await StartAsync(new WriteCosemObjectCommand(Target, ClockSetNow, null), profile, caller, tree.North);
        ErrorOr<TaskRunStartedResponse> freeForm =
            await StartAsync(FreeForm(CosemOperation.Get, "0-0:1.0.0.255", null), profile, caller, tree.North);

        AssertRefused(read, CosemErrorCodes.NotPermittedOnScope);
        AssertRefused(write, CosemErrorCodes.NotPermittedOnScope);
        AssertRefused(freeForm, CosemErrorCodes.NotPermittedOnScope);
    }

    // The same rights on the device's scope pass the check: the start goes on to the next rule, here the profile being
    // Pending (a Pending profile in both tests, so no run is written).
    [Fact]
    public async Task Cosem_right_held_on_the_current_scope_passes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North,
            RbacScenario.Read,
            DeviceProfilePermissions.CosemRead.Permission,
            DeviceProfilePermissions.CosemWrite.Permission,
            DeviceProfilePermissions.CosemFreeForm.Permission);

        ErrorOr<TaskRunStartedResponse> read =
            await StartAsync(new ReadCosemObjectCommand(Target, ClockGet), profile, caller, tree.North);
        ErrorOr<TaskRunStartedResponse> write =
            await StartAsync(new WriteCosemObjectCommand(Target, ClockSetNow, null), profile, caller, tree.North);
        ErrorOr<TaskRunStartedResponse> freeForm =
            await StartAsync(FreeForm(CosemOperation.Get, "0-0:1.0.0.255", null), profile, caller, tree.North);

        AssertRefused(read, CosemErrorCodes.ProfileNotReady);
        AssertRefused(write, CosemErrorCodes.ProfileNotReady);
        AssertRefused(freeForm, CosemErrorCodes.ProfileNotReady);
        Assert.All(
            [read, write, freeForm],
            started => Assert.DoesNotContain(started.Errors, error => error.Code == CosemErrorCodes.NotPermittedOnScope));
    }

    // M-4: a free-form value is at most 4096 characters.
    [Fact]
    public async Task Free_form_value_over_the_length_limit_is_invalid()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        string value = $"<OctetString Value=\"{new string('0', 4096)}\" />";

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(FreeForm(CosemOperation.Set, "0-0:96.1.0.255", value), profile);

        AssertRefused(started, nameof(SendCosemRequestCommand.ValueXml));
    }

    // Two tabs sending at once: the second is refused before a run is written, not left to fail on the table's index.
    [Fact]
    public async Task Second_start_while_one_unfinished_is_RequestInProgress()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        await QueueAsync(profile, device, runId, itemId);

        ErrorOr<TaskRunStartedResponse> read = await StartAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);
        ErrorOr<TaskRunStartedResponse> freeForm = await StartAsync(FreeForm(CosemOperation.Get, "0-0:1.0.0.255", null), profile);

        AssertRefused(read, CosemErrorCodes.RequestInProgress);
        AssertRefused(freeForm, CosemErrorCodes.RequestInProgress);
    }

    // Inside a run item, DeviceManagement failing for a moment is not a refusal: the check throws, so the item retries (an
    // exception is retried) instead of failing for good with a validation error on Id. NotFound and Forbidden still refuse
    // (Device_out_of_scope_is_refused).
    [Fact]
    public async Task Transient_DeviceManagement_error_in_a_run_item_throws_for_a_retry()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IRunItemContext>(_ => new FixedRunItem(Guid.CreateVersion7(), typeof(ReadCosemObjectCommand)));
            services.AddTransient<IRequestHandler<GetDeviceByIdQueryCommand, ErrorOr<DeviceQueryResponse>>, UnavailableDeviceManagement>();
        }));
        using IServiceScope scope = host.Services.CreateScope();
        IValidator<ReadCosemObjectCommand> validator = scope.ServiceProvider.GetRequiredService<IValidator<ReadCosemObjectCommand>>();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => validator.ValidateAsync(new ReadCosemObjectCommand(new DeviceProfileId(profile), ClockGet)));
    }

    // At the start (a page's circuit, no run item) a throw would end the circuit: the same DM failure refuses on Id with
    // its own message instead, and nothing is written.
    [Fact]
    public async Task Transient_DeviceManagement_error_at_start_is_refused_on_Id()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddTransient<IRequestHandler<GetDeviceByIdQueryCommand, ErrorOr<DeviceQueryResponse>>, UnavailableDeviceManagement>()));
        using IServiceScope circuit = host.Services.CreateScope();

        ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .StartTaskAsync(new ReadCosemObjectCommand(Target, ClockGet), [new TaskTarget(profile)]);

        Assert.True(started.IsError);
        Error error = Assert.Single(started.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(ReadCosemObjectCommand.Id), error.Code);
        Assert.Equal(DeviceProfileTexts.CosemDeviceManagementUnavailable.Default, error.Description);
    }

    // A retried item finds the row its first attempt wrote: it must reach the handler, which takes the row over, even
    // though every other rule would now refuse (here the profile went Pending meanwhile).
    [Fact]
    public async Task Retried_item_with_its_row_skips_the_checks()
    {
        (Guid profile, Guid device) = await ProfileOnDeviceAsync(AuthorizationScope.RootId);
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        await QueueAsync(profile, device, runId, itemId);
        var command = new ReadCosemObjectCommand(new DeviceProfileId(profile), "no.such.entry");

        ValidationResult retried = await ValidateInRunItemAsync(command, itemId);
        ValidationResult fresh = await ValidateInRunItemAsync(command, Guid.CreateVersion7());

        Assert.True(retried.IsValid, string.Join("; ", retried.Errors.Select(error => error.PropertyName)));
        Assert.False(fresh.IsValid);
    }

    [Fact]
    public void Cosem_tasks_are_one_per_record_and_not_schedulable()
    {
        TaskCatalog catalog = factory.Services.GetRequiredService<TaskCatalog>();

        foreach ((string name, Type type) in new[]
        {
            ("dc.device-profile.read-cosem-object", typeof(ReadCosemObjectCommand)),
            ("dc.device-profile.write-cosem-object", typeof(WriteCosemObjectCommand)),
            ("dc.device-profile.send-cosem-request", typeof(SendCosemRequestCommand)),
        })
        {
            TaskDescriptor task = Assert.IsType<TaskDescriptor>(catalog.ByName(name));
            Assert.Equal(type, task.RequestType);
            Assert.True(task.Settings.OnePerRecord, name);
            Assert.False(task.Settings.Schedulable, name);
            Assert.Equal(TimeSpan.FromMinutes(5), task.Settings.InactivityTimeout);
        }
    }

    /// <summary>The template's target id; the start replaces it with each target's.</summary>
    private static DeviceProfileId Target => new(Guid.Empty);

    private static SendCosemRequestCommand FreeForm(CosemOperation operation, string obis, string? valueXml) =>
        new(Target, operation, 8, obis, 2, valueXml);

    private static void AssertRefused(ErrorOr<TaskRunStartedResponse> started, string code)
    {
        Assert.True(started.IsError, "The start was not refused.");
        Assert.Contains(
            started.Errors,
            error => error.Type == ErrorType.Validation && error.Code == code);
        Assert.All(started.Errors, error => Assert.False(string.IsNullOrWhiteSpace(error.Description)));
    }

    /// <summary>Starts <paramref name="template"/> on one profile, as a page in <paramref name="scopeId"/> would for <paramref name="caller"/> (the development user by default).</summary>
    private async Task<ErrorOr<TaskRunStartedResponse>> StartAsync(
        ITaskCommand template, Guid profile, IUserContext? caller = null, Guid? scopeId = null, WebApplicationFactory<Program>? host = null)
    {
        using IServiceScope circuit = (host ?? factory).Services.CreateScope();

        if (caller is not null)
        {
            circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } scope)
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);
        }

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().StartTaskAsync(template, [new TaskTarget(profile)]);
    }

    /// <summary>The command's validator, resolved in a host whose scopes all run inside <paramref name="runItemId"/>.</summary>
    private async Task<ValidationResult> ValidateInRunItemAsync<TCommand>(TCommand command, Guid runItemId)
    {
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddScoped<IRunItemContext>(_ => new FixedRunItem(runItemId, typeof(TCommand)))));
        using IServiceScope scope = host.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IValidator<TCommand>>().ValidateAsync(command);
    }

    /// <summary>A host whose FID2 standard has a buffer that is read by meter: no shipped standard has one yet.</summary>
    internal WebApplicationFactory<Program> ByMeterHost() => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
        services => services.AddSingleton(DeviceStandardRegistry.FromTypes([typeof(ByMeterStandard), typeof(GoldcardDcuStandard)]))));

    private async Task QueueAsync(Guid profile, Guid device, Guid runId, Guid itemId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<CosemRequest> queued = await scope.ServiceProvider.GetRequiredService<ICosemRequestStore>().QueueAsync(
            CosemRequest.Queue(
                new DeviceProfileId(profile), device, "LDN-1", runId, itemId, CosemOperation.Get, 8, "0-0:1.0.0.255", 2,
                ClockGet, null, Guid.CreateVersion7(), DateTime.UtcNow),
            CosemTestTimings.Limits,
            CancellationToken.None);

        Assert.False(queued.IsError, queued.IsError ? queued.FirstError.Code : string.Empty);
    }

    /// <summary>
    /// A DeviceManagement device in <paramref name="scopeId"/>, its model's profile switched to FID2 with default keys,
    /// and its device profile named: a Ready FID2 profile. Returns the profile's id and the DM device's id.
    /// </summary>
    internal async Task<(Guid Profile, Guid Device)> ReadyProfileAsync(Guid? scopeId = null, DeviceStandardCode? standard = null)
    {
        (Guid profile, Guid device) = await ProfileOnDeviceAsync(scopeId ?? AuthorizationScope.RootId);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            DeviceProfile opened = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile))
                ?? throw new InvalidOperationException("The profile is gone.");
            DeviceModelProfile model = await WaitForModelProfileAsync(opened.DeviceModelId!);
            DeviceModelProfile tracked = (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetAsync(model.Id))!;
            tracked.Update(standard ?? Fid2Standard.StandardCode, tracked.ConnectionProfileId);
            tracked.SetDefaultKeys(NewKey(), NewKey(), NewKey());
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
            DeviceProfile tracked = (await profiles.GetAsync(new DeviceProfileId(profile)))!;
            tracked.Rename(new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()));

            if (standard == DeviceStandardCode.Generic)
            {
                // Generic derives no title: one is entered.
                tracked.EnterSystemTitle(new SystemTitle(System.Security.Cryptography.RandomNumberGenerator.GetBytes(SystemTitle.Length)));
            }

            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            DeviceProfile ready = (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile)))!;
            Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        }

        return (profile, device);
    }

    /// <summary>A DeviceManagement device created in <paramref name="scopeId"/> and the Pending profile its event opened.</summary>
    internal async Task<(Guid Profile, Guid Device)> ProfileOnDeviceAsync(Guid scopeId)
    {
        Guid device;

        using (IServiceScope circuit = factory.Services.CreateScope())
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);
            ISerginDispatcher dispatcher = circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>();
            Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
            device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        }

        DeviceProfile profile = await new DeviceProfileCommandTests(factory).WaitForLiveProfileAsync(device);
        Assert.Equal(DeviceProfileStatus.Pending, profile.Status);

        return (profile.Id.Value, device);
    }

    private async Task<DeviceModelProfile> WaitForModelProfileAsync(DeviceModelReference model)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        DateTime deadline = DateTime.UtcNow + DeliveryTimeout;

        while (true)
        {
            using (IServiceScope scope = factory.Services.CreateScope())
            {
                if (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(model) is { } found)
                {
                    return found;
                }
            }

            Assert.True(DateTime.UtcNow < deadline, "The model event did not reach the Connector in time.");
            await dm.RelayOnceAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    /// <summary>FID2 with one more object.</summary>
    internal sealed class ByMeterStandard : IDeviceStandard
    {
        public const string Buffer = "1-0:99.1.9.255";

        private readonly Fid2Standard fid2 = new();

        public DeviceStandardCode Code => fid2.Code;

        public string NameKey => fid2.NameKey;

        public string? DescriptionKey => fid2.DescriptionKey;

        public string? LogicalNameHintKey => fid2.LogicalNameHintKey;

        public CosemCatalog Catalog => fid2.Catalog;

        public CosemObjectList Objects { get; } = new(
        [
            new CosemObjectDefinition("test.buffer", 7, 1, Buffer, Attributes: [new CosemAttributeDefinition(2, "buffer", "array", false, ByMeter: true)]),
        ]);

        public string FirmwareObis => fid2.FirmwareObis;

        public DeviceSignIn SignIn => fid2.SignIn;

        public bool ForGatewaysOnly => fid2.ForGatewaysOnly;

        public bool DerivesSystemTitle => fid2.DerivesSystemTitle;

        public ErrorOr<LogicalDeviceName> ValidateName(string value) => fid2.ValidateName(value);

        public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered) => fid2.SystemTitleFor(name, entered);

        public LogicalDeviceName? NameFromDeviceId(string deviceIdText) => fid2.NameFromDeviceId(deviceIdText);
    }

    private sealed class UnavailableDeviceManagement : IRequestHandler<GetDeviceByIdQueryCommand, ErrorOr<DeviceQueryResponse>>
    {
        public Task<ErrorOr<DeviceQueryResponse>> Handle(GetDeviceByIdQueryCommand request, CancellationToken cancellationToken)
            => Task.FromResult<ErrorOr<DeviceQueryResponse>>(Error.Unexpected("Database.Unavailable", "The database did not answer."));
    }

    private sealed class FixedRunItem(Guid runItemId, Type requestType) : IRunItemContext
    {
        public Guid? RunItemId { get; } = runItemId;

        public Type? RequestType { get; } = requestType;
    }
}
