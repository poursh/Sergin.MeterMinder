# Goldcard DCU Listener Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Goldcard DCU logs in on its own port, stays connected, is read, and carries COSEM requests to itself and to the meters behind it, proven with a simulated DCU.

**Architecture:** A second DLMS listener in the Connector process has its own identifier and its own rule for unasked frames; everything after identification is shared. A new device standard, `goldcard-dcu`, tells readiness, the pages and the sender that the device signs in with a password (LLS) and that its meters need no keys. The DLMS library learns to sign in at the gateway without the meter prefix, and to skip to the next frame header after a frame that declares too few bytes.

**Tech Stack:** .NET 10, Blazor Server + MudBlazor, EF Core + Dapper on PostgreSQL, FluentValidation, xUnit, Gurux.DLMS, `Sergin.Dlms` (submodule), Docker Compose.

**Spec:** `docs/superpowers/specs/2026-12-25-goldcard-dcu-listener-design.md`

## Global Constraints

- Work only in `.claude/worktrees/goldcard-dcu`, branch `feature/goldcard-dcu`. Task 1 is in `src/Libraries/Dlms`, a separate repo with its own branch and PR.
- Every warning is an error. `.razor` holds markup only. Blazor injects `ISerginDispatcher`. Panels are `MudPaper Outlined="true" Elevation="0"`.
- Every visible text is a `TextDefinition` or `FieldText`. Its key goes in `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`, and its `fa` row in `docker-compose/.files/seed/dev-seed.sql`.
- Every write command has a validator beside its handler. New ids use `Guid.CreateVersion7()`. A new migration file gets a file-scoped namespace before the build.
- The password never appears in a log, response, event, exception or `ToString`. Raw SQL never selects the `password` column; it reads `password IS NOT NULL`. The content of a push is never logged.
- Options: `Sergin:Connector:Goldcard` with `Enabled` `false`, `ListenAddress` `127.0.0.1`, `Port` `4059`.
- Limits: DCU number 1 to 16 printable ASCII characters; password 1 to 32; meter number 1 to 32. Network id 0. One request at a time per Goldcard DCU.
- Nothing changes for FID2 devices: existing tests and golden files stay as they are.
- Live checks only in Docker Compose. Never start a host or the simulator on Windows. This rule goes into the brief of every subagent.
- Commit under the user's git identity, with no `Co-Authored-By` trailer. Push and open PRs only when the user says so.

**Running tests.** Build once, then run suites side by side with `--no-build`; two runs that both build lock each other's DLLs. Docker Desktop must run for the All tests.

```bash
dotnet build Sergin.MeterMinder.slnx
dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj --no-build                                   # Dlms tests
dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj --no-build --filter "FullyQualifiedName~<Class>"   # CN tests
dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --no-build --filter "FullyQualifiedName~<Class>"               # All tests
```

Paths below shorten `src/Modules/Connector/Sergin.MeterMinder.Connector.X` to `X`, and `tools/Sergin.MeterMinder.DeviceSimulator` to `Simulator`.

## Decisions this plan adds to the spec

1. A meter behind the DCU is reached with the **DCU's** password and client SAP, since the sign-in is the DCU's. The response timeout stays the meter's own.
2. When a request to a meter fails, the sign-in at the DCU is still released, because the next meter uses the same one.
3. The DCU's own endpoint is read again for each request, so a corrected password works without a reconnect.
4. The answers copy the example bytes of the vendor document: second byte `03`. Its table says `01`, and the DCU ignores the byte.
5. Switching a model to `goldcard-dcu` keeps stored keys and titles, hidden, so a wrong choice can be undone.

## Vendor frames

Used as fixtures by Tasks 1, 5 and 6. The simulator and the Connector each have their own frame code, and both are tested against these bytes.

| Name | Hex |
|---|---|
| Login | `00010001000100120A010C4743454439303030303030350011098ECF` (declares 18, carries 20) |
| Heartbeat | `00010001000100120C010C4743454439303030303030351109DE05` (declares 18, carries 19) |
| Login answer we send | `0001000100010012AA030C474345443930303030303035000000` (checksum zero) |
| Heartbeat answer we send | `0001000100010011CC030C4743454439303030303030350000` (17 declared, 17 carried) |
| Clock read, answer | `000100010001000DC0014F00080000010000FF0200`, `0001000100010012C4014F00090C07E70311050A2A06008000FF` |
| Meter read, answer | `000100010001001CE6000C313735383030303036343231C0014B00080000010000FF0200`, `0001000100010021E7000C313735383030303036343231C4014B00090C07E6080F01131016FFFFC400` |
| Push | `00010001000100480F4000000100020209060100630100FF010102031400000000000001D80A0C3137353830303030363432310205090C07E6080F01130F00FFFFC4001180120000060000000012093A` |

Login: code, reserved, number length, number, flag, `11`, signal, checksum (2). Heartbeat: the same without the flag.

## Review Focus

1. **The DCU's own answer comes after its timeout, while the next request runs.** That request may fail, but never shows the late value, and the one after it works. Test in Task 7.
2. **A wrong password is corrected while the DCU is connected.** The next request uses the new password. Test in Task 7.
3. **The DCU redials while its old socket still looks open.** Requests use the new socket, and closing the old one does not mark the DCU as disconnected. Test in Task 6.
4. **Login and first heartbeat arrive in one TCP packet, or the login one byte at a time.** The DCU is identified either way. Test in Task 6.
5. **A meter already has a binary address when its DCU becomes a Goldcard DCU.** The address dialog opens, shows the bytes, and accepts a meter number in their place. Test in Task 4.

---

### Task 1: DLMS library: sign in at the gateway, skip to the next header

**Files** (under `src/Libraries/Dlms/`, branch `feature/sign-in-at-gateway`):
- Modify: `Sergin.Dlms/DeviceConfiguration.cs`, `Sergin.Dlms/Protocols/Wrapper/WrapperMessageBuilder.cs`, `Sergin.Dlms/Connections/GatewayConnectionView.cs`, `Sergin.Dlms/DeviceContext.cs`, `Sergin.Dlms.Server/Connections/ClientConnection.cs`, `Sergin.Dlms.Server/SerginDlmsServer.cs`
- Test: `Sergin.Dlms.Tests/Connections/GatewayConnectionTests.cs`, `Hosting/ClientConnectionFrameTests.cs`, `Framing/WrapperFramingTests.cs`

**Interfaces, produces:**

```csharp
public bool SignInAtGateway { get; set; }        // GatewaySettings, default false
public bool SkipToNextFrame { get; init; }       // ConnectionOptions, default false
public bool SkipToNextFrame { get; set; }        // SerginDlmsServerConfiguration, default false; passed to ConnectionOptions
```

`LowLevelSecuritySettings.PullPassword` is hex already: `3132333435363738` for `12345678`.

- [ ] **Step 1:** In the worktree root run `git merge origin/main` (brings #106) and `git submodule update --init --recursive`. Then create the branch in the submodule.
- [ ] **Step 2: Write failing builder tests**: `Sign_in_at_gateway_leaves_association_and_release_unprefixed` (`frame[8]` is `0x60` for the AARQ and `0x62` for the RLRQ), `Sign_in_at_gateway_prefixes_the_request` (a Get of the clock with invoke id `4B` equals the vendor's meter read byte for byte), `Without_the_setting_the_association_keeps_its_prefix`.
- [ ] **Step 3: Write failing connection tests** over the loopback pair:
  - `One_sign_in_mixes_unprefixed_and_prefixed_frames`: an LLS `DeviceContext` on a view; the peer sees `60`, `E6`, `62` in this order, answers each in kind, and the Get's value is returned.
  - `Unprefixed_request_on_a_view_times_out_with_the_views_timeout`: view timeout 200 ms, connection timeout 5 s; `IOException` whose inner `SocketException` is `TimedOut`, in under 2 s.
  - `Failed_request_still_releases_at_the_gateway`: the peer answers the AARQ and never the `E6` request; it then receives `62`, and the caller gets the timeout.
- [ ] **Step 4: Write failing skip tests** with the option on: `Short_declared_length_does_not_spoil_the_next_frame` (vendor login, then vendor clock answer: two frames, the first 26 bytes long, the second intact), the same as a `[Theory]` with everything in one write, one byte per write, and a split inside the second header; `Without_the_option_nothing_is_skipped`.
- [ ] **Step 5: Run** Dlms tests. Expected: FAIL to compile.
- [ ] **Step 6: Implement.**
  - The builder decides by the root element of the XML: `AssociationRequest` and `ReleaseRequest` get no prefix when `SignInAtGateway` is on.
  - The view sends a frame whose byte 8 is not `E6` through the shared connection's own `SendAndWaitForResponse`, bounded by the view's timeout, and reports a timeout as the prefixed path does.
  - `DeviceContext` releases on every failure after the association when `SignInAtGateway` is on, and still reports the first error. It does not release on cancellation.
  - The skip drops bytes until `00 01 00 01` (version 1, source 1) and keeps up to 3 trailing bytes that may start it.
- [ ] **Step 7: Run** Dlms tests, then all CN tests. Expected: PASS. `git -C src/Libraries/Dlms status` shows no changed fixture.
- [ ] **Step 8: Commit** in the submodule: "Sign in at the gateway, and skip to the next frame header". **Stop and ask the user** before the push and the PR. The pointer is committed here only after that PR is merged: "Bump Dlms for sign-in at the gateway". Tasks 2 to 5 do not need the merge.

### Task 2: Standard, password and readiness

**Files:**
- Create: `Domain/DeviceStandards/GoldcardDcuStandard.cs`, `Domain/DeviceStandards/DeviceSignIn.cs`, `Domain/DeviceProfiles/DevicePassword.cs`, `Infrastructure.Data/DeviceProfiles/Converters/DevicePasswordConverter.cs`
- Modify: `Domain/DeviceStandards/{DeviceStandardCode,DeviceStandards,IDeviceStandard,Fid2Standard,GenericStandard}.cs`, `Domain/DeviceProfiles/{DeviceProfile,DeviceProfileReadiness,DeviceProfilePendingReason,IDeviceProfileRepository}.cs`, `Domain/DeviceModelProfiles/DeviceModelProfile.cs`, `Application/DeviceProfiles/DeviceProfileReassessor.cs`, `Infrastructure/DeviceProfiles/Repositories/DeviceProfileRepository.cs`, both EF configurations, `DeviceProfileTexts.cs`, `DeviceModelProfileTexts.cs`
- Migration: `AddDevicePassword`: `password bytea NULL` on `cn.device_profile` and `cn.device_model_profile`
- Test: extend `DeviceStandardTests`, `DeviceProfileReadinessTests`, `DeviceKeyProtectionTests`; create `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/GoldcardReadinessTests.cs`

**Interfaces, produces:**

```csharp
DeviceStandardCode.GoldcardDcu                     // stored "goldcard-dcu"
DeviceProfilePendingReason.PasswordMissing         // appended last
public enum DeviceSignIn { Keys, Password }
// IDeviceStandard
DeviceSignIn SignIn { get; }
bool ForGatewaysOnly { get; }

public sealed record DevicePassword                // equal by value; ToString hides it, as DeviceKey
{
    public const int MaxLength = 32;
    public DevicePassword(string value);           // ArgumentException, without the value, when not valid
    public string Value { get; }
    public static bool IsValid(string? value);     // 1 to 32 characters, ' ' to '~'
}

// DeviceProfile
public DevicePassword? Password { get; private set; }
public void SetPassword(DevicePassword password);
public void ClearPassword();
public DevicePassword? EffectivePassword(DeviceModelProfile? model);
// DeviceModelProfile: Password, SetDefaultPassword(DevicePassword), ClearDefaultPassword(); raise only on a change

DeviceProfileReadiness.Evaluate(profile, model, standard, derivedTitleHeldByOther, bool gatewaySignsIn = false);

// IDeviceProfileRepository; both answer as this unit of work holds the rows
Task<IReadOnlyCollection<DeviceProfile>> GetByGatewaysAsync(IReadOnlyCollection<DeviceReference> gatewayDeviceIds, CancellationToken cancellationToken = default);
Task<IReadOnlyDictionary<DeviceReference, DeviceModelReference>> GetModelsOfAsync(IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default);
```

`GoldcardDcuStandard`: names as `GenericStandard`; no derived title; `NameFromDeviceId` null; `FirmwareObis` `0-0:96.1.9.255`; `Catalog` and `Objects` are the clock entries (class 8) of the FID2 ones.

- [ ] **Step 1: Write failing rule tests** (no database): `Goldcard_code_round_trips_as_text`, `Goldcard_catalog_is_the_clock_only`, `Dcu_without_password_is_pending_PasswordMissing`, `Dcu_with_name_and_password_is_ready_without_keys_or_title`, `Dcu_with_no_name_is_pending_NoName`, `Meter_behind_it_is_ready_without_keys_or_title`, `Meter_behind_it_without_address_is_pending_NoGatewayAddress`, `Fid2_meter_behind_it_with_a_wrong_name_is_pending`, `Fid2_meter_behind_it_is_ready_when_its_title_is_in_use`, `Password_accepts_1_and_32_and_refuses_0_33_and_non_ascii`, `Password_never_prints`.
- [ ] **Step 2: Write failing Postgres tests** in `GoldcardReadinessTests`: `Own_password_wins_over_the_models`, `Clearing_the_model_default_makes_an_inheriting_dcu_pending`, `Changing_the_dcu_models_standard_rejudges_its_meters_in_the_same_save` (both directions), `Moving_the_dcu_to_another_model_rejudges_its_meters`, `Meters_judged_before_their_dcu_has_a_profile_are_rejudged_when_it_opens`, `Password_is_stored_protected` (the raw column does not contain the ASCII bytes).
- [ ] **Step 3: Run** `~DeviceStandardTests|FullyQualifiedName~DeviceProfileReadinessTests|FullyQualifiedName~GoldcardReadinessTests`. Expected: FAIL to compile.
- [ ] **Step 4: Implement the rule.** After the name checks: a `Password` standard needs only a password; a profile under a gateway that signs in needs only its address. The title of such a meter is derived when its standard derives one and it is free, and is otherwise null; it is never a reason to wait. The Goldcard DCU's stored title is left alone.
- [ ] **Step 5: Implement the reassessor.** `ReassessAllAsync` adds the live meters of every gateway in the batch, once each, with their own model profiles. `gatewaySignsIn` is true when the standard of the gateway's model profile has `SignIn == Password`. Look gateways and models up once per batch. All callers go through it, so consumers, fan-out and Sync need no change.
- [ ] **Step 6: Add the migration** with the command in `docs/architecture/module-layout.md`; make the namespace file-scoped. Texts: standard "Goldcard DCU"; pending reason "The password is missing".
- [ ] **Step 7: Run** `~Connector` in the All tests. Expected: PASS.
- [ ] **Step 8: Commit** "Add the Goldcard DCU standard, its password and its readiness".

### Task 3: Password commands and queries

**Files:**
- Create slices (Contracts, Application, Configurations, WebApi), each modelled on its key counterpart: `DeviceProfiles/Commands/SetPassword`, `DeviceProfiles/Commands/ClearPassword`, `DeviceModelProfiles/Commands/SetPassword`, `DeviceModelProfiles/Commands/ClearPassword`
- Modify: `Application/DeviceModelProfiles/Commands/Update/UpdateDeviceModelProfileCommandValidator.cs`, `Infrastructure/DeviceProfiles/Repositories/Queries/{DeviceProfileQueryRepository,CosemRequestQueryRepository}.cs`, `Infrastructure/DeviceModelProfiles/Repositories/Queries/DeviceModelProfileQueryRepository.cs`, both `*QueryResponse.cs`, `DeviceModelProfileListFields.cs` (comment), texts, both view configurations (hide the four commands from the generated views)
- Test: create `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DevicePasswordCommandTests.cs`; extend `DeviceProfileScopeTests`, `DeviceModelProfileCommandTests`

**Interfaces, produces:**

```csharp
SetDevicePasswordCommand(DeviceProfileId Id, string Password)            // permission.cn.devices.keys, scope check, ToString hides it
ClearDevicePasswordCommand(DeviceProfileId Id)
SetDefaultPasswordCommand(DeviceModelProfileId Id, string Password)      // the permission SetDefaultKeysCommand requires
ClearDefaultPasswordCommand(DeviceModelProfileId Id)
// each is a transition returning <Name>Response(Guid Id); Password is NotShown

// DeviceProfileQueryResponse, init properties
public ValueSource PasswordSource { get; init; }                         // Own, FromModel, NotSet
public bool GatewaySignsIn { get; init; }                                // the meter's gateway uses goldcard-dcu
// DeviceModelProfileQueryResponse: bool PasswordSet, after MasterKeySet
```

- [ ] **Step 1: Write failing tests**: `Set_password_makes_the_dcu_ready`, `Clear_password_falls_back_to_the_model`, `Blank_long_and_non_ascii_passwords_are_refused_without_repeating_them`, `Caller_without_the_keys_right_is_refused`, `Caller_without_the_right_on_the_device_scope_is_refused`, `Old_version_is_a_conflict`, `Responses_say_set_and_never_the_password` (serialize both responses; the text is absent), `Goldcard_standard_is_refused_on_a_meter_model`, `Goldcard_standard_is_refused_on_a_model_with_no_copy`, `Goldcard_standard_reads_back_in_list_detail_and_cosem_page`, `Inheriting_count_includes_the_password`.
- [ ] **Step 2: Run** `~DevicePasswordCommandTests`. Expected: FAIL to compile.
- [ ] **Step 3: Implement.** Dapper reads the standard into the enum by name, and `goldcard-dcu` is no enum name: select `replace(…standard, '-', '')` in the three query repositories. The list filter keeps comparing `p.standard` with the stored code. Texts: "Enter 1 to 32 characters: letters, digits, signs or spaces, in ASCII." and "Goldcard DCU is only for gateway/DCU models."
- [ ] **Step 4: Run** `~Connector|FullyQualifiedName~Commands|FullyQualifiedName~Localization|FullyQualifiedName~Permissions`. Expected: PASS after the new keys are in `catalog-keys.txt` and `dev-seed.sql`.
- [ ] **Step 5: Commit** "Set and clear a device password".

### Task 4: Connection panels and the address dialog

**Files** (under `Presentation.Blazor/`):
- Create: `DeviceProfiles/Components/SetPasswordDialog.razor(.cs)`, used by both panels
- Modify: `DeviceProfiles/Components/{DeviceConnectionPanel,EditDeviceConnectionDialog,SetGatewayAddressDialog,GatewayAddressList}.razor(.cs)`, `GatewayAddressDialogs.cs`, `DeviceModelProfiles/Components/{DeviceModelConnectionPanel,EditModelConnectionDialog}.razor(.cs)`, UI texts
- Test: create `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/GoldcardPanelTests.cs`

**Interfaces:** consumes Task 3. `GatewayMeterAddress` gains a trailing `bool AddressIsText = false`; `GatewayAddressList` gains `[Parameter] bool AddressIsText`.

Exact texts: "Password"; "Set password"; "Clear password"; "1 (fixed for this kind of DCU)"; "The DCU signs in to this meter. No keys are needed here."; "Meter number"; "Bytes sent: {Bytes}"; "Enter 1 to 32 characters in ASCII."

- [ ] **Step 1: Write failing tests**: `Dcu_panel_shows_password_and_its_source_and_no_keys_title_or_push_counter`, `Dcu_panel_says_one_request_at_a_time_whatever_the_profile_says` (profile limit 4), `Meter_behind_it_shows_the_no_keys_text_and_no_key_buttons`, `Fid2_panel_is_unchanged`, `Password_dialog_masks_and_never_prefills`, `Reader_without_the_keys_right_sees_no_password_buttons`, `Model_panel_shows_the_default_password_for_goldcard_only`, `Address_dialog_takes_a_meter_number_and_sends_its_ascii_bytes` (`175800006421` is stored as `313735383030303036343231`), `Address_dialog_opens_on_a_binary_address` (Review Focus 5: stored `00989A69`; the field is empty, the bytes are shown, a meter number saves), `Address_dialog_of_other_gateways_still_takes_hex`.
- [ ] **Step 2: Run** `~GoldcardPanelTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** The dialog converts text to hex itself and sends the existing `SetGatewayAddressCommand`. The address list shows the text and the bytes. `EditDeviceConnectionDialog` treats Goldcard as FID2: no title field, and the stored title is kept.
- [ ] **Step 4: Run** `~Panel|FullyQualifiedName~Dialog|FullyQualifiedName~Localization`. Expected: PASS.
- [ ] **Step 5: Commit** "Show a Goldcard DCU's password and meter numbers on the pages".

### Task 5: The simulated Goldcard DCU

**Files:**
- Create: `Simulator/Meters/{SimulatedGoldcardGateway,GoldcardMessages,GoldcardRecord}.cs`
- Modify: `Simulator/{SimulatorOptions,SimulatorFleet,DeviceSimulatorServiceCollectionExtensions}.cs`, `Simulator/Meters/SimulatedMeterServer.cs`, both appsettings files
- Test: create `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/SimulatedGoldcardGatewayTests.cs`; extend `SimulatorFleetTests`

**Interfaces, produces:**

```csharp
public sealed class SimulatorGoldcardOptions       // SimulatorOptions.GoldcardGateways
{
    public int Count { get; set; }                                   // Development: 1
    public int ConnectorPort { get; set; } = 4059;
    public uint FirstNumber { get; set; } = 90_000_005;              // "GCED90000005"
    public int MetersPerGateway { get; set; } = 3;
    public long FirstMeterNumber { get; set; } = 175_800_006_421;
    public string Password { get; set; } = "12345678";
    public double HeartbeatSeconds { get; set; } = 30;
    public bool ShortLengths { get; set; } = true;
    public bool HeartbeatDuringReads { get; set; }
    public bool PushDuringReads { get; set; }
    public int SilentMeters { get; set; }
    public int ResponseDelayMilliseconds { get; set; }
}

internal static class GoldcardMessages
{
    static byte[] Login(string number, byte signal, bool shortLength);
    static byte[] Heartbeat(string number, byte signal, bool shortLength);
    static byte[] Push(uint block, string meterNumber);              // the vendor's push for block 1, 175800006421
}

// Singleton for tests; thread-safe counters
internal sealed class GoldcardRecord
{
    int Logins, HeartbeatAnswers, SignIns, RefusedSignIns, RefusedRequests, PushesSent, Confirmations, MostRequestsAtOnce;
}
```

The simulated DCU serves LLS with `SimulatedMeterServer` in a second mode: password instead of HLS-GMAC, no ciphering, no public client, given names in place of a `MeterIdentity`. A DCU answers `0-0:96.1.9.255` for its firmware. State is kept in memory only: meter numbers do not fit the state file's serials.

- [ ] **Step 1: Write failing frame tests**: `Login_heartbeat_and_push_match_the_vendor_bytes` (login and heartbeat for signal 9; compare all but the 2 checksum bytes, which the simulator sends as zeros), `Right_lengths_when_ShortLengths_is_off` (20 and 19).
- [ ] **Step 2: Write failing behaviour tests** with a raw TCP peer: `Sends_login_first_and_nothing_else_until_it_is_answered`, `Sends_heartbeats_at_the_interval`, `Reads_clock_serial_and_firmware_after_a_password_sign_in`, `Wrong_password_is_refused`, `Request_before_the_sign_in_is_refused`, `Prefixed_request_reaches_the_meter_after_one_unprefixed_sign_in`, `Unknown_meter_address_gets_no_answer_and_is_counted`, `Unconfirmed_push_is_repeated_at_the_next_heartbeat`, `Setting_the_clock_changes_the_next_read`.
- [ ] **Step 3: Write failing option tests**: `Bad_goldcard_settings_fail_start_naming_the_key` (negative counts, port 0 and 65536, empty and 33-character password, heartbeat 0), `Meters_count_0_is_allowed_with_a_goldcard_gateway`.
- [ ] **Step 4: Run** `~SimulatedGoldcardGatewayTests|FullyQualifiedName~SimulatorFleetTests`. Expected: FAIL to compile.
- [ ] **Step 5: Implement.** On a sign-in the DCU gives the same association request to each meter's server and discards those answers, and the same for the release: that is how a meter's server becomes ready without a sign-in of its own. A second association request while signed in is accepted. The fleet's `Dialler` gets its port, so FID2 devices keep `Simulator:ConnectorPort`.
- [ ] **Step 6: Run** `~Simulator` in the CN tests. Expected: PASS.
- [ ] **Step 7: Commit** "Simulate a Goldcard DCU".

### Task 6: The listener, login, heartbeat and first read

Needs Task 1 merged and its pointer committed. Until then this can be written against the local submodule branch, but not committed: a commit that points at an unmerged submodule commit does not build elsewhere.

**Files:**
- Create: `Infrastructure/Dlms/Identification/{GoldcardFrames,GoldcardLoginIdentifierProvider,GoldcardLink}.cs`
- Modify: `Infrastructure/Dlms/{ConnectorListenerOptions,ConnectorListenerExtensions,IDeviceDirectory,EfDeviceDirectory}.cs`, `Identification/ConnectorDeviceConfiguration.cs`, `Reading/MeterReader.cs`
- Test: create `Connector/GoldcardFramesTests.cs`, `EndToEnd/GoldcardConnectTests.cs` in the CN tests; extend `ConnectorOptionsTests`, `Support/{ConnectorAndFleet,InMemoryDeviceDirectory}.cs`, and `EfDeviceDirectoryTests` in the All tests

**Interfaces, produces:**

```csharp
public sealed class GoldcardListenerOptions { bool Enabled; string ListenAddress = "127.0.0.1"; int Port = 4059; }   // ConnectorListenerOptions.Goldcard

internal enum GoldcardFrameKind { Login, Heartbeat, Push }
internal static class GoldcardFrames
{
    static bool IsUnsolicited(byte[] frame);                         // frame[8] is 0A, 0C or 0F
    static bool TryRead(byte[] frame, out GoldcardFrameKind kind, out string number, out byte? signal);   // tolerates a missing tail; number and signal empty for a push
    static byte[] LoginAnswer(string number);
    static byte[] HeartbeatAnswer(string number);
}
internal sealed class GoldcardLoginIdentifierProvider : IDeviceIdentifierProvider;
internal sealed class GoldcardLink;                                  // the DataReceived handler of one connection

// IDeviceDirectory
Task<DeviceEndpoint?> FindReadyByNameAsync(string logicalDeviceName, CancellationToken cancellationToken);   // only a Ready device that signs in by password and is under no gateway
// DeviceEndpoint, trailing
byte[]? Password = null       // ASCII bytes. Set: sign in by password; both key arrays are then empty. With a Route: the DCU's password and SAP

// test support
ConnectorAndFleet.GoldcardPort; Task AddGoldcardAsync(int meters, Dictionary<string, string?>? simulator = null, string password = "12345678"); GoldcardRecord GoldcardOf(int fleet);
InMemoryDeviceDirectory.AddGoldcardGateway(string name, string password); AddBehindGoldcard(string name, string gatewayName, byte[] address); SetPassword(string name, string password);
```

- [ ] **Step 1: Write failing frame tests**: `Vendor_login_and_heartbeat_are_read` (`GCED90000005`, signal 9), `Login_cut_after_the_declared_18_bytes_is_read`, `Answers_match_the_table`, `Number_length_beyond_the_frame_is_refused`, `Empty_and_17_character_numbers_are_refused`, `Get_response_and_prefixed_answer_are_not_unsolicited`.
- [ ] **Step 2: Write failing option tests**: `Goldcard_is_off_by_default`, `Bad_goldcard_values_fail_start_naming_the_key` (address `x`, ports -1 and 65536, a port equal to `Sergin:Connector:Port`), `Equal_ports_are_allowed_when_one_is_0_or_goldcard_is_off`.
- [ ] **Step 3: Write failing loopback tests** in `GoldcardConnectTests`:
  - `Dcu_logs_in_and_its_clock_serial_and_firmware_are_recorded`, with short and with right lengths; no object list is read
  - `Unknown_number_and_pending_profile_are_refused_without_an_answer`
  - `Name_of_a_fid2_profile_is_refused`, `Fid2_meter_on_the_goldcard_port_is_refused`, `Goldcard_dcu_on_the_fid2_port_is_refused`
  - `Silent_connection_is_closed_after_the_identification_timeout`
  - `Wrong_password_fails_the_read_and_keeps_the_connection`
  - `Heartbeat_is_answered_during_a_slow_read`, `Heartbeat_with_another_number_closes_the_connection`
  - `Repeated_login_is_answered`, `Repeated_login_with_another_number_closes_the_connection`
  - `Push_is_never_confirmed_and_never_an_answer` (`PushDuringReads`; `Confirmations` is 0, the read succeeds, one warning is logged, and no log line holds `175800006421`)
  - `Both_listeners_serve_at_once`
  - `Login_split_or_joined_with_a_heartbeat_is_accepted` (Review Focus 4)
  - `Redial_replaces_the_old_socket` (Review Focus 3: a second login with the first socket open; the DCU stays online after the first one closes)
- [ ] **Step 4: Write failing directory tests** (Postgres): `Dcu_is_found_by_exact_name_with_its_password` (`gced90000005` finds nothing), `Limit_is_1_whatever_the_profile_says`, `Meter_endpoint_has_the_dcus_password_and_sap_and_its_own_timeout`, `Meter_is_not_usable_when_its_dcu_has_no_password`, `Goldcard_profile_with_an_old_title_is_not_found_by_title`, `Fid2_endpoints_are_unchanged`.
- [ ] **Step 5: Run** `~Goldcard|FullyQualifiedName~ConnectorOptionsTests` in the CN tests. Expected: FAIL to compile.
- [ ] **Step 6: Implement.**
  - The options are checked only when `Enabled`. The second `AddServer` is named `goldcard`, with `SkipToNextFrame` on and `IsUnsolicitedFrame = GoldcardFrames.IsUnsolicited`.
  - Login order: wait for the frame, look the number up, attach `GoldcardLink`, remember the endpoint, answer `AA`. Log the signal, and an unknown number as event `connector.identification.unknown-dcu`.
  - `GoldcardLink` runs on the read loop: it must not block, and it catches what a send throws. It drops other frames that nobody waits for.
  - Password endpoints: `IsGateway` is true for the DCU itself, `MaxParallelAssociations` is 1. `ConnectorDeviceConfiguration` sets `LowLevelSecuritySettings` with the password in hex and no HLS settings, plus `SignInAtGateway` for a route.
  - `MeterReader` skips the object list for a password endpoint without a route.
- [ ] **Step 7: Run** all CN tests, and `~EfDeviceDirectoryTests` in the All tests. Expected: PASS.
- [ ] **Step 8: Commit** "Listen for Goldcard DCUs on their own port".

### Task 7: Requests to the DCU and its meters

**Files:**
- Modify: `Infrastructure/Dlms/Identification/ConnectorDeviceConfigurationProvider.cs`; `Cosem/CosemRequestSender.cs` and `Cosem/CosemRequestWorker.cs` only where a test below fails
- Test: create `EndToEnd/GoldcardRequestTests.cs` in the CN tests (pattern: `GatewayRequestTests`)

**Interfaces:** consumes Tasks 1, 5 and 6. Produces nothing new.

- [ ] **Step 1: Write failing tests**:
  - `Read_and_set_the_dcus_clock`, `Read_and_write_a_meter_behind_it`, `Answer_in_blocks_is_joined`
  - `Heartbeat_and_push_during_a_request_do_not_disturb_it`
  - `Two_waiting_requests_never_overlap`: a DCU request and two meter requests with a 200 ms delay; `MostRequestsAtOnce` is 1 and all three succeed
  - `Silent_meter_fails_alone`: its request times out, the next meter's succeeds, and the DCU stays connected
  - `Late_answer_of_a_meter_is_never_the_next_requests_result`
  - `Late_answer_of_the_dcu_is_never_the_next_requests_result` (Review Focus 1: hold the DCU's Get answer until after the timeout; the next request does not return it, and the one after succeeds)
  - `Corrected_password_is_used_without_a_reconnect` (Review Focus 2: `SetPassword` on the directory; the next request succeeds and `Logins` is still 1)
  - `Due_meters_are_read_through_the_dcu`
  - `Dcu_that_hangs_up_hands_back_unsent_requests`
- [ ] **Step 2: Run** `~GoldcardRequestTests`. Expected: `Corrected_password_is_used_without_a_reconnect` FAILS. Others may pass already; that is the point of sharing the path.
- [ ] **Step 3: Implement.** For an endpoint with a password, `GetConfig` reads it again with `FindByProfileAsync` and remembers it. When it is no longer usable, the request fails and names no value.
- [ ] **Step 4: Run** all CN tests. Expected: PASS.
- [ ] **Step 5: Commit** "Send requests to a Goldcard DCU and its meters".

### Task 8: Development data, Compose, documentation and the live check

**Files:**
- Modify: `docker-compose/.files/seed/dev-seed.sql`, `docker-compose/docker-compose.yml`, `Infrastructure/Dlms/{ConnectorDevSeedOptions,ConnectorDevSeeder}.cs`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/{appsettings.json,appsettings.Development.json,Dockerfile,README.md}`, `docker-compose/CLAUDE.md`, `src/Modules/Connector/CLAUDE.md`, `.claude/CLAUDE.md` (port list and host line), `docs/architecture/hosts.md` if it lists the port
- Test: extend `ConnectorDevSeederTests`

**Interfaces, produces:** `Sergin:Connector:DevSeed:Goldcard` with `Count` (0; Development 1), `FirstNumber`, `MetersPerGateway`, `FirstMeterNumber`, `Password`, defaults equal to the simulator's; `DcuModelName` `GC-DCU-100`; `MeterModelName` `GC-1P-100`.

- [ ] **Step 1: Write failing tests**: `Seeds_a_ready_goldcard_dcu_and_its_meters`, `Second_run_changes_nothing`, `Keeps_a_password_someone_changed`, `Leaves_goldcard_out_until_the_copy_knows_it`, `Count_0_seeds_none`.
- [ ] **Step 2: Run** `~ConnectorDevSeederTests`. Expected: FAIL.
- [ ] **Step 3: Implement the seeds.** `dev-seed.sql` adds manufacturer Goldcard, model `GC-DCU-100` (kind gateway), model `GC-1P-100`, device `GCED90000005` and meters `175800006421` to `175800006423` under it, plus their copy rows, with ids derived from the names as for `SRG2000700000001`. The seeder adds a connection profile "Goldcard LLS" (client SAP 1, not the default), puts it and the password on the DCU's model, leaves the meter model Generic, and sets each address to the ASCII bytes of the meter number.
- [ ] **Step 4: Implement the hosting.** Development sets `Goldcard:Enabled` `true`. Compose publishes `127.0.0.1:4059:4059`, and sets `Simulator__GoldcardGateways__Count: "1"`. The Dockerfile exposes 4059 and sets the Goldcard listen address the way it sets the first one.
- [ ] **Step 5: Write the documentation.** The host README gets a Goldcard section with the options, and this warning: the login proves nothing, the password is sent in clear, so open the port only on a private network or VPN. It also says that no real DCU has been tested, and that pushes are not stored or confirmed.
- [ ] **Step 6: Run** the full All tests and CN tests side by side. Expected: PASS.
- [ ] **Step 7: Live check in Docker Compose only.** Run `docker ps` first, and ask the user before replacing a running stack. Then `DOCKER_REGISTRY=goldcard/ docker compose -p goldcard -f docker-compose/docker-compose.yml up --build -d`, run `dev-seed.sql`, and `docker restart Sergin.Connector`. With a headless browser on `http://localhost:5002` check:
  - the DCU shows as connected, with password "Set" and "1 (fixed for this kind of DCU)"
  - its clock is read and set on the COSEM page, and a meter behind it is read
  - the DCU is still connected after two heartbeats, and a FID2 meter still reads
  - the Connector log holds neither the password nor push content

  Stop with `down`, never `down -v`.
- [ ] **Step 8:** Run both `graphify` commands from `.claude/CLAUDE.md`. **Commit** "Seed, publish and document the Goldcard listener".
- [ ] **Step 9: Stop and ask the user** before the push and the PR. The PR text says: deploy `Hosts.All` first, since it migrates the database; and a capture from a real DCU is needed before a site uses this.
