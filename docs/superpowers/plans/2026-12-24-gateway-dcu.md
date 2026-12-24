# Gateway/DCU Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An operator records a DCU, registers meters under it in DeviceManagement, gives each its address in the Connector, and every COSEM request to those meters travels through the DCU's connection.

**Architecture:** DeviceManagement (`dm`) owns the device kind and the meter-to-gateway link and publishes the link. The Connector (`cn`) copies it, owns the meter's address on the gateway, and routes a claimed request to the gateway's socket. The DLMS library matches answers to meters by the gateway prefix, so one socket can carry one association or several.

**Tech Stack:** .NET 10, Blazor Server + MudBlazor 9, EF Core + Dapper on PostgreSQL, MediatR through `ISerginDispatcher`, FluentValidation, xUnit, Gurux.DLMS, `Sergin.Dlms` (submodule).

**Spec:** `docs/superpowers/specs/2026-12-24-gateway-dcu-design.md`

## Global Constraints

- Work in `.claude/worktrees/gateway-dcu`, branch `feature/gateway-dcu`. Submodules are initialised there. Task 1 commits inside `src/Libraries/Dlms` on branch `feature/gateway-connection`; that repo gets its own PR.
- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable).
- `.razor` holds markup only; C# goes in `.razor.cs`. Blazor injects `ISerginDispatcher`. Panels are `MudPaper Outlined="true" Elevation="0"`.
- Every visible text is a `TextDefinition` or `FieldText`, and its key goes in `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`. The code says `Gateway`; the UI says "Gateway/DCU".
- New ids use `Guid.CreateVersion7()`. Every write command has a validator next to its handler.
- Raw SQL on a soft-deletable table adds `deleted_at_utc IS NULL`; on `dm.device` it adds `ScopeColumns.ReachSql`, except checks that decide a refusal, which look in every scope.
- A new migration file gets a file-scoped namespace before the build. A new unique key ships with its index in the same task.
- DeviceManagement references no Connector type, text or permission.
- Keys never appear in events, logs, HTML or `ToString`.
- Gateway prefix: `E6` request, `E7` response, then network id (1 byte), address length (1 byte), address, APDU.
- Limits: network id 0 to 255, default 0. Address 1 to 32 bytes, stored as bytes, shown as upper-case hex. `MaxParallelAssociations` 1 to 16, default 1.
- Times: unclaimed window 30 s, claimed grace 30 s, sign of life every 5 s, presence renewed every 15 s and valid for 45 s, meter read age 24 h, meter check every 15 min.
- Commit under the user's git identity. No `Co-Authored-By` trailer.

**Running tests.** Build once, then run suites side by side with `--no-build`. Two `dotnet test` runs that both build lock each other's DLLs.

```bash
dotnet build Sergin.MeterMinder.slnx
dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj --no-build --filter "FullyQualifiedName~<Class>"
dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --no-build --filter "FullyQualifiedName~<Class>"   # Docker must run
dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj --no-build
```

Below, **CN tests** is the second command's project, **All tests** the third's, **Dlms tests** the fourth's.

## Review Focus

1. **A meter times out and its answer arrives while another meter's request waits on the same DCU.** The answer is dropped; the other meter gets its own. Tests in Tasks 1 and 9.
2. **A meter is unregistered or moved while its request is pending.** The request follows the live link, or fails with a text that says the link changed; it never goes to the old address. Test in Task 9.
3. **A meter behind the DCU sends a push before the DCU's own push.** The socket is still identified as the DCU. Test in Task 8.
4. **The DCU redials while its old socket still looks open.** New requests use the new socket; the slots of the old one do not stay taken. Test in Task 9.
5. **Two operators register the same meter under two DCUs at once.** One succeeds; the other gets the normal version conflict (412) and the link is not overwritten. Test in Task 3.

---

### Task 1: DLMS library: answers matched per meter

**Files** (all under `src/Libraries/Dlms/`):
- Create: `Sergin.Dlms/Connections/GatewayAddress.cs`, `Sergin.Dlms/Connections/Interfaces/IGatewayConnection.cs`, `Sergin.Dlms/Connections/GatewayConnectionView.cs`
- Modify: `Sergin.Dlms/Connections/DeviceConnection.cs`, `Sergin.Dlms/Protocols/Wrapper/WrapperProtocol.cs:16`, `Sergin.Dlms.Server/Connections/ClientConnection.cs`
- Test: `Sergin.Dlms.Tests/Framing/WrapperFramingTests.cs`; create `Sergin.Dlms.Tests/Connections/GatewayConnectionTests.cs`

**Interfaces, produces:**

```csharp
// Value equality over the bytes: it is a dictionary key.
public sealed class GatewayAddress : IEquatable<GatewayAddress>
{
    public GatewayAddress(byte networkId, byte[] physicalAddress);   // 1..255 bytes, copied
    public byte NetworkId { get; }
    public ReadOnlyMemory<byte> PhysicalAddress { get; }
    // The address of a wrapper frame whose APDU starts with 0xE7; false for any other or a truncated prefix.
    public static bool TryReadResponse(ReadOnlySpan<byte> wrapperFrame, [NotNullWhen(true)] out GatewayAddress? address);
}

public interface IGatewayConnection
{
    Task<byte[]> SendAndWaitForResponse(byte[] data, GatewayAddress address, TimeSpan timeout, CancellationToken cancellationToken = default);
}

// On DeviceConnection. Throws InvalidOperationException when the inner connection is not an IGatewayConnection.
public DeviceConnection OpenGatewayView(string deviceId, GatewayAddress address, TimeSpan responseTimeout);
```

- [ ] **Step 1: Write the failing framing tests** with golden files: `GatewayGetCiphered` (`TestKeys.Gcm()`), `ParseGatewayResponse` (input `E70006000102030405C401C1000600000064` in a wrapper frame; `IsGatewayResponse` is true, `XmlPdu` root is `GetResponse`), `ParseGatewayResponseCiphered`, and:

```csharp
[Fact]
public async Task Public_association_keeps_the_gateway_prefix()
{
    var protocol = new WrapperProtocol(ConfigurationWith(Gateway()), new RecordingConnection());
    IProtocolContext context = await protocol.Establish(forPublicRequest: true);
    byte[] frame = context.DlmsMessageBuilder.Build(Samples.GetNormal().ToXml());
    Assert.Equal(16, frame[3]);      // public client
    Assert.Equal(0xE6, frame[8]);    // prefix
}
```

- [ ] **Step 2: Write the failing connection tests** over a loopback `TcpClient` pair:
  - `Two_meters_waiting_get_their_own_answers`: requests to addresses A and B wait together; the peer answers B then A; each task gets its own frame.
  - `Late_answer_of_a_timed_out_meter_is_dropped`: A times out after 200 ms; a request to B waits; the peer sends A's answer then B's; B's task gets B's frame.
  - `Unprefixed_frame_answers_only_the_gateway_itself`: with only A waiting, an unprefixed frame leaves A waiting; with an unprefixed request waiting, it completes that one.
  - `Prefixed_frame_does_not_answer_the_gateway_itself`.
  - `Second_request_to_the_same_address_is_refused`: `InvalidOperationException`.
  - `Closing_the_socket_fails_every_waiting_request`: each throws `IOException`.
  - `Disposing_a_view_leaves_the_socket_open`.
- [ ] **Step 3: Run** Dlms tests. Expected: FAIL to compile, types missing.
- [ ] **Step 4: Implement.** `ClientConnection` implements `IGatewayConnection` and keeps `_pendingReply` for unprefixed frames, plus a `ConcurrentDictionary<GatewayAddress, TaskCompletionSource<byte[]>>`. `Route` tries `TryReadResponse` first; a prefixed frame with no waiter is dropped, never queued as unclaimed. One `SemaphoreSlim` serializes `Stream.WriteAsync`. The view wraps the inner connection, not the outer `DeviceConnection`, whose lock is held for a whole exchange. The public builder becomes `new WrapperMessageBuilder(16, 1, Configuration.GatewaySettings)`.
- [ ] **Step 5: Run** Dlms tests, then CN tests in full. Expected: PASS, with no existing golden file changed (`git -C src/Libraries/Dlms status` lists only new fixtures).
- [ ] **Step 6: Commit** in the submodule: "Match gateway answers to the meter that was asked". Then commit the pointer here: "Bump Dlms for gateway connections".

### Task 2: Device kind on the model

**Files** (under `src/Modules/DeviceManagement/`):
- Create: `*.Domain/Manufacturers/DeviceModels/DeviceKind.cs`
- Modify: `DeviceModel.cs`, `Manufacturer.cs` (`AddModel`, `DeviceModelAddedDomainEvent`), `AddDeviceModelCommand.cs` with handler, validator and WebApi model, `DeviceModelAddedIntegrationEvent.cs` and translator, `GetAllDeviceModelsListItem.cs`, model list, detail and device list queries, `DeviceListFields`, EF mapping, model and device view configurations, texts
- Migration: `AddDeviceModelKind` (`dm.device_model.kind`, text, not null, default `'meter'`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/DeviceManagement/DeviceKindTests.cs`

**Interfaces, produces:**
- `enum DeviceKind { Meter, Gateway }` in DM's Domain. Stored lower case.
- `Manufacturer.AddModel(DeviceModelName name, DeviceKind kind, DateTime addedAtUtc)`.
- `AddDeviceModelCommand(ManufacturerId RootId, DeviceModelName Name, DeviceKind Kind = DeviceKind.Meter)`.
- `DeviceModelAddedIntegrationEvent(…, string ManufacturerName, string Kind = "meter")`; `GetAllDeviceModelsListItem(…, string ManufacturerName, DeviceKind Kind = DeviceKind.Meter)`.
- `GetDeviceListItem` and `DeviceQueryResponse` gain a trailing `DeviceKind Kind = DeviceKind.Meter`; the kind is added to `devices.proto`, `DeviceGrpcService` and `GetDeviceByIdGrpcInvoker`.

- [ ] **Step 1: Write failing tests**: `Added_model_keeps_its_kind`, `Existing_models_are_meters` (insert a row without `kind` by SQL; it reads `Meter`), `Added_event_carries_kind`, `Event_without_kind_reads_as_meter` (deserialize the old JSON), `Device_list_shows_and_filters_by_kind`, `Unknown_kind_is_refused` (`(DeviceKind)9` is a validation error on `Kind`); extend `DeviceGrpcRoundTripTests` with the kind.
- [ ] **Step 2: Run** All tests, `~DeviceKindTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Rename keeps its shape: no command changes the kind. The add form shows the hint "The type cannot be changed later. To fix a wrong type, remove the model and add it again."
- [ ] **Step 4: Run** `~DeviceKindTests|FullyQualifiedName~DeviceGrpcRoundTripTests|FullyQualifiedName~Manufacturers`. Expected: PASS.
- [ ] **Step 5: Commit** "Give device models a kind: meter or gateway".

### Task 3: Register and unregister meters under a gateway

**Files** (under `src/Modules/DeviceManagement/`):
- Modify: `*.Domain/Devices/Device.cs`, `IDeviceRepository.cs` and its implementation, `UpdateDeviceCommandValidator`, `DeleteDeviceCommandValidator`, device queries, `devices.proto` and both gRPC sides, EF mapping, `DeviceTexts`
- Create: Contracts, Application and Configurations slices `Devices/Commands/RegisterUnderGateway/` and `Devices/Commands/UnregisterFromGateway/` (pattern: `SetExpectedFirmware`); `Devices/Commands/GetGatewayMeters/`; `Devices/Events/DeviceGatewaySetIntegrationEvent.cs` and translator
- Migration: `AddDeviceGateway` (`dm.device.gateway_id` nullable, FK to `dm.device` `ON DELETE RESTRICT`, index `ix_device_gateway_id`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/DeviceManagement/DeviceGatewayTests.cs`

**Interfaces, produces:**

```csharp
public DeviceIntenralId? GatewayId { get; private set; }                       // Device
public void RegisterUnder(DeviceIntenralId gatewayId, DateTime changedAtUtc);  // raises only on a change
public void Unregister(DateTime changedAtUtc);
public sealed record DeviceGatewaySetDomainEvent(Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceIntenralId? GatewayId) : IDomainEvent;

RegisterDeviceUnderGatewayCommand(DeviceIntenralId Id, DeviceIntenralId GatewayId)    // transitions, DevicePermissions.Update, meter's version
UnregisterDeviceFromGatewayCommand(DeviceIntenralId Id)
[IntegrationEventName("dm.device.gateway-set.v1")]
DeviceGatewaySetIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId, Guid? GatewayId)

GetGatewayMetersQueryCommand(DeviceIntenralId GatewayId) → GatewayMetersResponse(IReadOnlyList<GatewayMeterItem> Meters, int InOtherScopes)
GatewayMeterItem(Guid Id, string DeviceId, string DeviceModelName, string ScopePath, Guid Version)   // Version: the meter's RowVersion value
IDeviceRepository.CountMetersOfGatewayAsync(DeviceIntenralId gatewayId, CancellationToken)            // live meters, every scope
IDeviceRepository.GetKindAsync(DeviceIntenralId id, CancellationToken) : Task<DeviceKind?>            // current scope
```

`DeviceQueryResponse` and `GetDeviceListItem` gain trailing `Guid? GatewayId = null, string? GatewayDeviceId = null`.

- [ ] **Step 1: Write failing tests**, one per row of the spec's table: `Register_links_meter_and_publishes`, `Target_that_is_a_meter_is_refused`, `Gateway_under_gateway_is_refused`, `Meter_under_another_gateway_is_refused_naming_it`, `Gateway_outside_the_current_scope_is_refused_as_not_found`, `Delete_gateway_with_meter_in_other_scope_is_refused_with_count`, `Deleted_meter_no_longer_blocks_delete`, `Gateway_with_meters_cannot_take_a_meter_model`, `Registered_meter_cannot_take_a_gateway_model`, `Unregister_clears_and_publishes_null`, `Unregister_of_unregistered_meter_publishes_nothing`, `Gateway_meters_query_counts_other_scopes`, `Second_register_with_old_version_is_a_conflict` (Review Focus 5: two registers from one version; the second is 412 and the first link stands); extend the gRPC round trip with the gateway.
- [ ] **Step 2: Run** `~DeviceGatewayTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Refusal texts: "This device is not a gateway.", "A gateway cannot be registered under a gateway.", "This meter is already registered under {gateway}. Unregister it first.", "{count} meters are registered under this gateway. Unregister them first."
- [ ] **Step 4: Run** `~DeviceGatewayTests|FullyQualifiedName~DeviceGrpcRoundTripTests|FullyQualifiedName~Devices`. Expected: PASS.
- [ ] **Step 5: Commit** "Register meters under a gateway".

### Task 4: DeviceManagement pages

**Files** (under `*.DeviceManagement.Presentation.Blazor/Devices/`):
- Create: `Components/GatewayMetersPanel.razor(.cs)`, `Components/DeviceGatewayPanel.razor(.cs)`, `Components/RegisterMetersDialog.razor(.cs)`, `Components/UnregisterMeterDialog.razor(.cs)`
- Modify: `DeviceManagementPanels.cs` (both on `DeviceManagementPanelKeys.Device`, order 5), `DeviceUiTexts.cs`, `DeviceViewConfiguration.cs` (hide both commands from the generated views; gateway column)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/DeviceManagement/GatewayPanelsTests.cs`

**Interfaces:** consumes Task 3's commands and query. Layout: the approved mockup, https://claude.ai/artifact/HK3CEGJozgZDM9iT9uqiy9.

Exact warning texts, shown as `MudAlert Severity.Warning` above the confirm button:
- Register: "This changes the record in MeterMinder only. The DCU is not told. Make sure the DCU itself is set up to serve this meter. Then enter the meter's address in its Connection panel."
- Unregister: "This changes the record in MeterMinder only. The DCU is not told and may still serve this meter. The address in the Connection panel is cleared."

- [ ] **Step 1: Write failing tests** (pattern: `DeviceFirmwarePanelTests`): `Gateway_page_lists_its_meters`, `Gateway_page_says_how_many_are_in_other_scopes`, `Meter_page_links_to_its_gateway`, `Meters_panel_is_absent_on_a_meter`, `Register_dialog_shows_the_warning_and_only_free_meters`, `One_refusal_does_not_stop_the_other_meters`, `Unregister_dialog_shows_the_warning`, `Reader_without_update_sees_no_buttons`.
- [ ] **Step 2: Run** `~GatewayPanelsTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** The dialog searches meters on the server (device list query, kind Meter, no gateway) and sends one command per picked meter, at the version it read. It stays open listing refused meters with their reasons.
- [ ] **Step 4: Run** `~GatewayPanelsTests|FullyQualifiedName~DeviceFirmwarePanelTests|FullyQualifiedName~Localization`. Expected: PASS.
- [ ] **Step 5: Commit** "Show and change a gateway's meters on the device page".

### Task 5: Connector copy, address and readiness

**Files** (under `src/Modules/Connector/`):
- Modify: `*.Domain/DeviceProfiles/DeviceProfile.cs`, `DeviceProfileReadiness.cs`, `DeviceProfilePendingReason`, `*.Domain/Devices/` device model copy, the `dm.device-model.added.v1` consumer, `SyncFromDeviceManagementCommandHandler.cs`, EF mappings, `DeviceProfileTexts`
- Create: `*.Application/DeviceProfiles/Events/DeviceGatewaySetConsumer.cs`; slice `DeviceProfiles/Commands/SetGatewayAddress/`
- Migration: `AddDeviceGateways`: `cn.device_model.kind` default `'meter'`; on `cn.device_profile`: `gateway_device_id`, `gateway_source_at_utc`, `gateway_network_id`, `gateway_physical_address` (bytea); unique index `ix_device_profile_gateway_address` on (`gateway_device_id`, `gateway_network_id`, `gateway_physical_address`) where not deleted and the address is not null
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceProfileGatewayTests.cs`

**Interfaces, produces:**

```csharp
public sealed record GatewayNetworkId(byte Value) : IValueObject<byte>;
public sealed record GatewayPhysicalAddress                       // value equality over the bytes; ToString is hex
{
    public const int MaxLength = 32;
    public byte[] Value { get; }
    public static ErrorOr<GatewayPhysicalAddress> FromHex(string hex);   // spaces ignored, any case
}
// DeviceProfile
public DeviceReference? GatewayDeviceId { get; private set; }
public bool ApplyGateway(DeviceReference? gatewayDeviceId, DateTime occurredOnUtc);  // strictly newer only; a changed gateway clears the address and raises DeviceProfileChanged
public void SetGatewayAddress(GatewayNetworkId networkId, GatewayPhysicalAddress address);

SetGatewayAddressCommand(DeviceProfileId Id, byte NetworkId, string PhysicalAddressHex)   // transition, permission.cn.devices.update, checked again on the device's scope
DeviceProfilePendingReason.NoGatewayAddress                                               // last check, after KeyMissing
```

- [ ] **Step 1: Write failing tests**: `Link_event_sets_gateway_and_makes_profile_pending`, `Older_link_event_changes_nothing`, `Setting_the_address_makes_it_ready`, `Changing_or_clearing_the_gateway_clears_the_address`, `Repeated_link_to_the_same_gateway_keeps_the_address`, `Missing_key_is_reported_before_missing_address`, `Address_is_unique_per_gateway_and_network` (same address on network 1 is allowed), `Address_for_a_direct_meter_is_refused`, `Bad_hex_and_33_bytes_are_refused`, `Caller_without_the_right_on_the_device_scope_is_refused`, `Sync_copies_kind_and_gateway`, `Sync_clears_a_gateway_that_is_gone`.
- [ ] **Step 2: Run** `~DeviceProfileGatewayTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Sync writes the gateway with the same source-time rule it uses for the expected firmware. Pending text: "the meter is under a gateway and has no address there".
- [ ] **Step 4: Run** `~DeviceProfile|FullyQualifiedName~DeviceManagementCopyTests|FullyQualifiedName~SyncProgressTests`. Expected: PASS.
- [ ] **Step 5: Commit** "Copy the gateway link and hold each meter's address".

### Task 6: Parallel limit and the Connection panel

**Files** (under `src/Modules/Connector/`):
- Modify: `*.Domain/ConnectionProfiles/ConnectionProfile.cs`, its Create and Update commands, validators, WebApi models, queries, view configuration and texts; `DeviceProfileQueryResponse` and `DeviceProfileQueryRepository`; `DeviceConnectionPanel.razor(.cs)`; `DeviceProfileUiTexts`
- Create: `DeviceProfiles/Components/SetGatewayAddressDialog.razor(.cs)`, `GatewayAddressList.razor(.cs)`; query slice `DeviceProfiles/Commands/GetGatewayAddresses/`
- Migration: `AddMaxParallelAssociations` (`cn.connection_profile.max_parallel_associations` not null default 1)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/GatewayConnectionPanelTests.cs`; extend `ConnectionProfileTests.cs`

**Interfaces, produces:**
- `MaxParallelAssociations(int Value)` with `Min = 1`, `Max = 16`; a trailing parameter on `ConnectionProfile.Create` and `Update`, and on both commands with default 1.
- `DeviceProfileQueryResponse` gains `string Kind`, `Guid? GatewayDeviceId`, `string? GatewayDeviceIdText`, `byte? GatewayNetworkId`, `string? GatewayPhysicalAddress`, `int? MaxParallelAssociations` (effective).
- `GetGatewayAddressesQueryCommand(Guid GatewayDeviceId)` → `IReadOnlyList<GatewayAddressItem(Guid ProfileId, Guid DeviceId, string DeviceIdText, byte? NetworkId, string? PhysicalAddress, string Status, Guid Version)>`, only devices the caller reaches through DeviceManagement.

- [ ] **Step 1: Write failing tests**: `Limit_defaults_to_1_and_accepts_16`, `Limit_0_and_17_are_refused`, `Gateway_panel_shows_effective_limit_and_source`, `Gateway_panel_lists_meter_addresses_and_status`, `Address_list_hides_meters_out_of_reach`, `Meter_panel_shows_gateway_and_address`, `Direct_meter_panel_shows_no_gateway_rows`, `Dialog_prefills_network_0`, `Dialog_keeps_what_was_typed_on_a_refusal`.
- [ ] **Step 2: Run** `~GatewayConnectionPanelTests|FullyQualifiedName~ConnectionProfileTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Field label "Meters served at once behind a gateway"; help "1 serves meters one after another. More interleaves them: use it only for a gateway that supports it. Applies at the gateway's next connection."
- [ ] **Step 4: Run** the same filter plus `|FullyQualifiedName~DeviceConnectionPanelTests|FullyQualifiedName~Localization`. Expected: PASS.
- [ ] **Step 5: Commit** "Set the parallel limit and the meter addresses in the Connection panel".

### Task 7: A DCU in the simulator

**Files** (under `tools/Sergin.MeterMinder.DeviceSimulator/`):
- Create: `Meters/SimulatedGateway.cs`, `Meters/GatewayFrame.cs`
- Modify: `Meters/MeterType.cs` (`Gateway = 200`), `Meters/SimulatedMeterServer.cs` (a gateway has no active energy and no disconnect control), `SimulatorOptions.cs`, `SimulatorFleet.cs`, both appsettings files
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/SimulatedGatewayTests.cs`

**Interfaces, produces:**

```csharp
internal static class GatewayFrame
{
    public static bool TryUnwrap(byte[] frame, out byte networkId, out byte[] address, out byte[] inner);  // inner: a wrapper frame with no prefix
    public static byte[] WrapResponse(byte[] innerFrame, byte networkId, byte[] address);                  // E7
}
public sealed class SimulatorGatewayOptions   // Simulator:Gateways
{
    public int Count { get; set; }                        // 0; Development 1
    public uint FirstSerial { get; set; } = 1;
    public int MetersPerGateway { get; set; } = 5;
    public uint FirstMeterSerial { get; set; } = 10_001_001;
    public int ResponseDelayMilliseconds { get; set; }
    public int SilentMeters { get; set; }                 // the first n meters of each gateway never answer
    public bool PushMetersFirst { get; set; }             // forwards one meter push before its own
}
// A meter's address: its serial, 4 bytes big-endian. Network id 0.
public static byte[] AddressOf(uint serial);              // on SimulatedGateway
```

- [ ] **Step 1: Write failing tests** with `RawHes`: `Gateway_answers_its_own_unprefixed_request`, `Prefixed_request_reaches_the_meter_and_the_answer_has_the_E7_prefix`, `Unknown_address_is_discarded`, `Silent_meter_never_answers`, `Two_meters_are_served_in_parallel` (delay 300 ms, two requests sent back to back, both answered within 500 ms), `Default_options_start_no_gateway`.
- [ ] **Step 2: Run** CN tests, `~SimulatedGatewayTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** One socket per gateway; each prefixed frame runs in its own task; writes are serialized; one `SimulatedMeterServer` per meter, never entered by two frames at once.
- [ ] **Step 4: Run** `~Simulator`. Expected: PASS.
- [ ] **Step 5: Commit** "Simulate a gateway with meters behind it".

### Task 8: Identify a gateway and read it

**Files** (under `*.Connector.Infrastructure/Dlms/`):
- Modify: `IDeviceDirectory.cs`, `EfDeviceDirectory.cs`, `Identification/ConnectivityPushIdentifierProvider.cs`, `Identification/ConnectorDeviceConfigurationProvider.cs`, `Reading/DeviceReading.cs`, `Reading/FirstContactReader.cs`; the domain's `DeviceReadValues` and `cn.device.read.v1` (energy becomes optional); test support `InMemoryDeviceDirectory.cs`, `ConnectorAndFleet.cs`
- Create: `Reading/MeterReader.cs` (the reading steps, moved out of `FirstContactReader`)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/GatewayFirstContactTests.cs`; extend `EfDeviceDirectoryTests.cs`

**Interfaces, produces:**

```csharp
public sealed record GatewayRoute(string GatewayName, byte NetworkId, byte[] PhysicalAddress);
// DeviceEndpoint gains trailing: bool IsGateway = false, int MaxParallelAssociations = 1, GatewayRoute? Route = null
// IDeviceDirectory
Task<DeviceEndpoint?> FindByProfileAsync(Guid profileId, CancellationToken cancellationToken);   // Ready only; same rules as FindReadyAsync
// Shared by first contact and Task 10. Returns false when a step failed (already logged and recorded in OnlineDevices).
internal Task<bool> MeterReader.ReadAsync(DeviceEndpoint endpoint, DeviceConnection connection, DateTime connectedAtUtc, CancellationToken cancellationToken);
internal static DeviceConfiguration ConnectorDeviceConfiguration.For(DeviceEndpoint endpoint);   // sets GatewaySettings when Route is set
// DeviceReading.EnergyWh becomes long?
// ConnectorAndFleet
Task AddGatewayAsync(int meters, Dictionary<string, string?>? simulator = null, int maxParallel = 1);
```

- [ ] **Step 1: Write failing tests**: `Gateway_is_identified_and_read_without_energy` (clock, serial and firmware are recorded, no failure), `Forwarded_meter_push_first_still_identifies_the_gateway` (Review Focus 3, `PushMetersFirst`), `Registered_meter_that_dials_directly_is_not_accepted`, `Forwarded_push_during_a_read_does_not_break_it`; in `EfDeviceDirectoryTests`: `Endpoint_of_a_meter_behind_a_gateway_carries_its_route`, `Endpoint_of_a_gateway_carries_its_limit`, `Pending_profile_has_no_endpoint_by_id`.
- [ ] **Step 2: Run** CN tests `~GatewayFirstContactTests` and All tests `~EfDeviceDirectoryTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** A push of a profile with a `Route` is verified, logged as `connector.identification.behind-gateway` and skipped without storing its counter; the loop waits for the next push within the same deadline.
- [ ] **Step 4: Run** CN tests in full and All tests `~EfDeviceDirectoryTests`. Expected: PASS.
- [ ] **Step 5: Commit** "Identify a gateway by its own push and read it".

### Task 9: Send requests through the gateway

**Files:**
- Modify: `*.Infrastructure/CosemRequests/ICosemRequestQueue.cs`, `CosemRequestQueue.cs`, `CosemWork`, `CosemRequestStore.cs` (expire, fail-silent and sweep rules), `Dlms/Cosem/CosemRequestWorker.cs`, `CosemRequestSender.cs`, `Dlms/Reading/OnlineDevices.cs`; `*.Application/…/CosemRequestRunner.cs`; the COSEM page and its texts; the FID2 catalog lookup; `InMemoryCosemRequestQueue.cs`
- Create: `*.Infrastructure/Dlms/Cosem/GatewaySlots.cs`
- Migration: `AddCosemRequestLastSeen` (`cn.cosem_request.last_seen_at_utc` nullable)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/GatewayRequestTests.cs`, `…/Connector/GatewaySlotsTests.cs`; extend `CosemRequestQueueTests.cs`, `CosemRequestStoreTests.cs`, `CosemPageTests.cs`

**Interfaces, produces:**

```csharp
public sealed record GatewayCapacity(string GatewayName, int FreeSlots);
// ICosemRequestQueue
Task<IReadOnlyList<CosemWork>> ClaimAsync(IReadOnlyCollection<string> directNames, IReadOnlyCollection<GatewayCapacity> gateways, string claimedBy, int max, CancellationToken cancellationToken);
Task TouchAsync(IReadOnlyCollection<string> gatewayNames, IReadOnlyCollection<Guid> inFlight, string claimedBy, CancellationToken cancellationToken);
// CosemWork gains: Guid DeviceProfileId, string? GatewayName
/// One per open gateway connection; a new connection of the same gateway gets a new one.
internal sealed class GatewaySlots(int capacity)
{
    public int Free { get; }
    public IDisposable? TryTake();
}
```

The claim, whose per-gateway limit the signature does not determine:

```sql
WITH direct AS MATERIALIZED (
    SELECT r.id FROM cn.cosem_request r
    JOIN cn.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
    WHERE <claimable> AND p.gateway_device_id IS NULL AND r.logical_device_name = ANY(@Names)
    ORDER BY r.requested_at_utc LIMIT @Max FOR UPDATE OF r SKIP LOCKED),
behind AS MATERIALIZED (
    SELECT q.id FROM unnest(@Gateways, @Slots) AS g(name, slots)
    CROSS JOIN LATERAL (
        SELECT r.id FROM cn.cosem_request r
        JOIN cn.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
        LEFT JOIN cn.device_profile gp ON gp.device_id = p.gateway_device_id AND gp.deleted_at_utc IS NULL
        WHERE <claimable> AND (gp.logical_device_name = g.name OR (p.gateway_device_id IS NULL AND r.logical_device_name = g.name))
        ORDER BY r.requested_at_utc LIMIT g.slots FOR UPDATE OF r SKIP LOCKED) q)
UPDATE cn.cosem_request r SET status = 'claimed', claimed_by = @ClaimedBy, claimed_at_utc = now()
FROM (SELECT id FROM direct UNION ALL SELECT id FROM behind) picked
WHERE r.id = picked.id AND r.status = 'pending'
```

`<claimable>`: `r.status = 'pending' AND GREATEST(r.requested_at_utc, r.last_seen_at_utc) > now() - make_interval(secs => @UnclaimedSeconds)`. Postgres `GREATEST` ignores NULL. Two CTEs are needed: Postgres refuses `FOR UPDATE` inside a `UNION`. A gateway's own name is passed in `@Gateways`, never in `@Names`.

- [ ] **Step 1: Write failing store and queue tests** (All tests): `Claim_takes_a_meter_behind_a_connected_gateway`, `Claim_never_exceeds_the_free_slots`, `Gateways_own_request_takes_a_slot`, `Registered_meter_is_not_claimed_by_its_own_socket`, `Unregistered_meter_is_claimed_directly_again`, `Touched_pending_request_outlives_the_window`, `Touched_claimed_request_is_not_silent`, `Untouched_rows_expire_as_before`, `Sweep_uses_the_same_rule`.
- [ ] **Step 2: Write failing slot and end-to-end tests** (CN tests): `Slots_never_exceed_capacity`, `Returning_a_slot_twice_frees_one`; `Read_write_and_action_reach_the_right_meter`, `Limit_1_never_overlaps` and `Limit_3_overlaps_and_answers_match` (record association intervals in the simulator), `Silent_meter_fails_alone` (its request fails at its own response timeout, the next meter succeeds, the socket stays open), `Late_answer_does_not_reach_the_next_meter` (Review Focus 1), `Link_changed_after_the_claim_fails_the_request` (Review Focus 2), `Redialled_gateway_gets_fresh_slots` (Review Focus 4), `Gateway_lost_before_the_send_releases`, `Gateway_lost_during_the_send_fails_once`.
- [ ] **Step 3: Write failing page tests**: `Page_names_the_gateway`, `Unclaimed_request_says_the_gateway_is_not_connected`, `Waiting_request_says_waiting_for_the_gateway`, `Gateway_offers_no_disconnect`.
- [ ] **Step 4: Run** the three groups. Expected: FAIL.
- [ ] **Step 5: Implement.** The worker takes slots before it claims and returns the unused ones. A gateway gets its slots only after its own first read has ended. For a meter behind a gateway the sender loads `FindByProfileAsync`, checks `Route.GatewayName` against the claimed gateway, opens `OpenGatewayView` with the endpoint's response timeout, and holds the meter's `MeterSessions` lock. `TouchAsync` runs every 5 s on its own timer, so a long association cannot delay it. Texts: "The gateway of this meter is not connected.", "Waiting for the gateway", "The meter's gateway or address changed. Send the request again.", "The meter is not ready."
- [ ] **Step 6: Run** CN tests in full and All tests `~Cosem`, side by side. Expected: PASS.
- [ ] **Step 7: Commit** "Send COSEM requests through the meter's gateway".

### Task 10: Read the gateway's meters

**Files:**
- Create: `*.Infrastructure/Dlms/Reading/GatewayMeterReads.cs`
- Modify: `IDeviceDirectory.cs`, `EfDeviceDirectory.cs`, `ConnectorListenerOptions.cs` (`GatewayMeterReadAgeHours` 24, `GatewayMeterCheckMinutes` 15, both above zero), `CosemRequestWorker.cs`, `InMemoryDeviceDirectory.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/GatewayMeterReadTests.cs`; extend `ConnectorOptionsTests.cs`

**Interfaces:**
- Consumes: `MeterReader.ReadAsync`, `FindByProfileAsync` (Task 8), `GatewaySlots` (Task 9).
- Produces: `IDeviceDirectory.ListMetersToReadAsync(Guid gatewayProfileId, TimeSpan age, CancellationToken) : Task<IReadOnlyList<GatewayMeterToRead(Guid ProfileId, byte NetworkId, byte[] PhysicalAddress)>>`: Ready meters never read, or last read longer ago than `age`, oldest first.

- [ ] **Step 1: Write failing tests**: `Gateway_connects_and_its_meters_are_read` (clock, serial, energy, firmware of all 5), `Recently_read_meter_is_skipped`, `Operator_request_goes_before_waiting_reads` (limit 1, 5 due meters, 300 ms delay: the request completes after at most one more read), `Failed_meter_is_tried_once_per_connection`, `New_address_makes_a_failed_meter_due_again`, `Newly_registered_meter_is_read_at_the_next_check`; options: 0 is refused for both.
- [ ] **Step 2: Run** `~GatewayMeterReadTests|FullyQualifiedName~ConnectorOptionsTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** The worker's loop is the only place that hands out slots: it claims operator requests first, then gives each slot still free to the next due meter. Attempts are remembered in memory per connection by profile and address.
- [ ] **Step 4: Run** CN tests in full. Expected: PASS.
- [ ] **Step 5: Commit** "Read the meters behind a gateway once a day".

### Task 11: Live connection sign

**Files:**
- Create: `*.Connector.Domain/Devices/DevicePresence.cs`, its EF mapping, `*.Infrastructure/Dlms/Presence/DevicePresenceWriter.cs` (hosted service, listener only) and `IDevicePresenceStore.cs` with its Dapper implementation
- Modify: `DeviceProfileQueryResponse`, `DeviceProfileQueryRepository`, `DeviceConnectionPanel.razor(.cs)`, `DeviceProfileUiTexts`, `ConnectorListenerExtensions.cs`
- Migration: `AddDevicePresence` (`cn.device_presence`: `device_profile_id` key, `connector` text, `connected_at_utc`, `last_seen_at_utc`; index on `connector`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DevicePresenceTests.cs`; `tests/Sergin.MeterMinder.Connector.IntegrationTests/Connector/DevicePresenceWriterTests.cs`

**Interfaces, produces:**

```csharp
internal interface IDevicePresenceStore
{
    // One transaction: upserts these as seen now() by this connector and deletes its other rows.
    Task RenewAsync(string connector, IReadOnlyCollection<ConnectedDevice> connected, CancellationToken cancellationToken);
}
internal sealed record ConnectedDevice(Guid ProfileId, DateTime ConnectedAtUtc);
// DeviceProfileQueryResponse gains: DateTime? ConnectedSinceUtc, bool? GatewayConnected (null for a device under no gateway)
```

- [ ] **Step 1: Write failing tests**: `Renewed_device_is_connected`, `Row_older_than_45_seconds_is_not_connected`, `Device_missing_from_a_renewal_is_not_connected`, `Device_that_moved_to_another_connector_stays_connected` (the old Connector's next renewal does not delete the new one's row), `Renewal_does_not_change_the_profile_version`, `Meter_behind_a_gateway_shows_the_gateways_state`, `Panel_shows_connected_and_not_connected`; writer: `Writes_at_once_when_a_device_connects`, `Clears_its_rows_on_stop`, `Survives_a_store_that_throws`.
- [ ] **Step 2: Run** `~DevicePresence` in both projects. Expected: FAIL.
- [ ] **Step 3: Implement.** The connector name is the worker's `claimedBy` value. The panel polls every 15 s and stops when it is disposed. Chip texts: "Connected", "Not connected", "Gateway connected", "Gateway not connected".
- [ ] **Step 4: Run** the same filter plus `~DeviceConnectionPanelTests` and `~WorkerHostTests`. Expected: PASS.
- [ ] **Step 5: Commit** "Show live whether a device is connected".

### Task 12: Dev data, documentation and a full walk

**Files:**
- Modify: `docker-compose/.files/seed/dev-seed.sql`, `ConnectorDevSeeder.cs`, `ConnectorDevSeedOptions.cs`, simulator settings in `docker-compose/docker-compose.yml`, `src/Modules/DeviceManagement/CLAUDE.md`, `src/Modules/Connector/CLAUDE.md`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`
- Test: extend `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/ConnectorDevSeederTests.cs`

**Interfaces:** consumes Task 7's serials and `AddressOf`. Seeded: model `ITF-DCU-50` (gateway), device `SRG2000700000001`, meters `SRG0010710001001` to `SRG0010710001005` on `ITF-1P-100`, all registered under it.

- [ ] **Step 1: Write failing tests**: `Seeder_sets_the_address_of_each_gateway_meter`, `Seeder_keeps_an_address_set_by_hand`, `Seeding_twice_changes_nothing`.
- [ ] **Step 2: Run** `~ConnectorDevSeederTests`. Expected: FAIL. **Step 3: Implement**, then run again. Expected: PASS.
- [ ] **Step 4: Update the three documents**: kind and link rules, the clearing of the address, slots and the sign of life, presence, the simulator options.
- [ ] **Step 5: Build, then run all suites side by side** with `--no-build`: Dlms, CN, UserAccess unit and All tests. Expected: PASS, 0 warnings.
- [ ] **Step 6: Walk it in the running app** with Hosts.All, the Connector and the simulator: open the DCU, see Connected and its five meters read; unregister one and see the warning; register it again, set its address, read its clock; stop the simulator and see Not connected and the gateway text on a new request. Record the result in the PR.
- [ ] **Step 7: Rebuild the graph** in the main checkout after the merge, not here.
- [ ] **Step 8: Commit** "Seed a gateway and document it".

## Merging

1. The `Sergin.Dlms` PR first (Task 1).
2. One PR here for Tasks 2 to 12, with the submodule pointer on the merged Dlms commit. Registering has no effect on routing before Task 9, so the parts are not released separately.
