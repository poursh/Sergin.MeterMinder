# FID2 Device Simulator and Connector Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A simulator that plays 100 FAHAM FID2 meters, and the Connector service they dial into, which identifies each meter, logs in with HLS-GMAC and reads three values.

**Architecture:** The simulator (`tools/`) runs one `GXDLMSSecureServer` subclass per meter behind its own outbound TCP socket. The Connector (`src/Hosts/`) is a worker service built on `Sergin.Dlms.Server`'s existing `AddDlmsService` hosting, plus an identifier provider, a configuration provider and a post-registration reader. Two small seams go into the `Sergin.Dlms` submodule first.

**Tech Stack:** .NET 10, `Gurux.DLMS` 9.0.2609.2201 (server side in the simulator, client side through `Sergin.Dlms`), generic host, xUnit 2.9.3, `System.Diagnostics.Metrics`.

**Spec:** `docs/superpowers/specs/2026-12-02-device-simulator-and-connector-design.md` (read the "Added after code review" section; it changes two things the earlier sections say).

## Global Constraints

- `TreatWarningsAsErrors`, `AnalysisMode=All`, SonarAnalyzer and `EnforceCodeStyleInBuild` apply to every new project; nullable on; file-scoped namespaces; no `@code` (no Razor here anyway).
- Central Package Management: `PackageReference` has no `Version`. Add `<PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.14" />` to `Directory.Packages.props` (alphabetical) in Task 3.
- Every new project is registered in `Sergin.MeterMinder.slnx`: the simulator under a new `/tools/` folder, the Connector under `/src/Hosts/`, the test project under `/tests/`.
- Keys are never in code. Tests may hold the FID2 interoperability test keys (spec §17.2) as test constants: authentication key `D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF`, global unicast encryption key `000102030405060708090A0B0C0D0E0F`, master key `00112233445566778899AABBCCDDEEFF`. Development `appsettings.Development.json` files may hold the same values; no other config file may.
- Wrapper addressing: management client SAP 1, public client SAP 16, pre-established client SAP 102, server logical device 1.
- Security: suite 0, policy 3 (authenticated and encrypted), HLS-GMAC (mechanism 5).
- Changes under `src/Libraries/Dlms/` are commits in the `Sergin.Dlms` submodule, on a branch `connector-hooks` inside the submodule. They go to that repo as one PR at the end; nothing is pushed during the tasks.
- The worktree needs `git -c core.longpaths=true submodule update --init --recursive` before the first build (one UserAccess path is over 260 characters).
- Commit messages end with no Claude co-author trailer (project rule).

## Review Focus

1. **Two pushes back to back.** On a meter's first run the installation push and the connectivity push leave together and may arrive in one TCP read. Identification must still succeed and the meter must still be read. Pinned in Task 8.
2. **A meter that connects and never pushes.** The Connector closes it after the identification timeout, logs it, and keeps serving other meters. Pinned in Task 8.
3. **An idle connection outlives the receive timeout.** Nothing is sent between reads; an identified meter must stay connected well past `ReceiveTimeout`. Pinned in Task 8.
4. **Connector restart with meters running.** Meters redial and are read again; the Connector's invocation counter must start above each meter's stored one (Public-client read), so no replay rejection. Pinned in Task 9.
5. **Simulator restart.** Frame counters continue from the state file; every meter is read again with no rejection. Pinned in Task 9.

---

### Task 1: `ClientConnection` keeps frames nobody was waiting for (Sergin.Dlms)

**Files:**
- Modify: `src/Libraries/Dlms/Sergin.Dlms.Server/Connections/ClientConnection.cs`
- Test: `src/Libraries/Dlms/Sergin.Dlms.Tests/Hosting/ClientConnectionFrameTests.cs`

**Interfaces:**
- Produces: `public Task<byte[]> WaitForFrameAsync(TimeSpan timeout, CancellationToken cancellationToken = default)` on `ClientConnection`. Returns the oldest frame received while no `ReadAsync` waiter and no `DataReceived` subscriber existed, or waits for the next one. Throws `TimeoutException` after `timeout`. A frame is one `Stream.ReadAsync` result, as today.

- [ ] **Step 1: Create the submodule branch** — `git -C src/Libraries/Dlms switch -c connector-hooks`.
- [ ] **Step 2: Write the failing tests** (loopback `TcpListener` on port 0; the client side is a raw `TcpClient`):
  - `WaitForFrameAsync_ReturnsAFrameSentBeforeAnyoneWaited` — client writes `[0x00,0x01,0x00,0x01,0x00,0x66,0x00,0x01,0xAA]` right after connect; the test sleeps 200 ms, then `await connection.WaitForFrameAsync(TimeSpan.FromSeconds(2))` equals those bytes.
  - `WaitForFrameAsync_WaitsForTheNextFrame` — call first, write 100 ms later; returns the bytes.
  - `WaitForFrameAsync_ThrowsTimeoutException_WhenNothingArrives` — 300 ms timeout.
  - `DataReceived_StillRaised_WhenSubscribed` — subscribe before writing; the event fires and `WaitForFrameAsync` then times out (the frame is not also queued).
- [ ] **Step 3: Run** `dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj --filter ClientConnectionFrameTests` — expected: FAIL, `WaitForFrameAsync` not defined.
- [ ] **Step 4: Implement** — in `StartReadingStreamInBackground`, when `_waiter == 0` and `DataReceived` is null, enqueue the frame into a bounded `Channel<byte[]>` (capacity 8, `BoundedChannelFullMode.DropOldest`) instead of dropping it; `WaitForFrameAsync` reads that channel with a linked timeout token.
- [ ] **Step 5: Run the whole Sergin.Dlms test project** — expected: all PASS.
- [ ] **Step 6: Commit in the submodule** — `git -C src/Libraries/Dlms commit -am "Keep frames that arrive before anyone waits for them"` (add the new test file first).

### Task 2: Post-registration hook `IDeviceConnectedHandler` (Sergin.Dlms)

**Files:**
- Create: `src/Libraries/Dlms/Sergin.Dlms.Server/Hosting/DlmsService/Interfaces/IDeviceConnectedHandler.cs`
- Modify: `src/Libraries/Dlms/Sergin.Dlms.Server/Hosting/DlmsService/DependencyInjection/SerginDlmsBackgroundService.cs`
- Test: `src/Libraries/Dlms/Sergin.Dlms.Tests/Hosting/SerginDlmsBackgroundServiceTests.cs` (add tests)

**Interfaces:**
- Produces: `public interface IDeviceConnectedHandler { Task OnConnectedAsync(DeviceConnection connection, CancellationToken cancellationToken); }` in namespace `Sergin.Dlms.Server.Hosting.DlmsService.Interfaces`. The background service resolves `IEnumerable<IDeviceConnectedHandler>` and, for each new connection, awaits `IDeviceConnectionManager.Register` and then calls every handler in registration order. A handler's exception is logged with the device id and does not stop the next handler or the server.

- [ ] **Step 1: Write the failing tests** — extract the `NewDeviceConnected` reaction into `internal Task HandleNewConnectionAsync(DeviceConnection connection, CancellationToken cancellationToken)` so it is testable without sockets:
  - `HandleNewConnection_RegistersThenCallsEveryHandler` — a recording manager and two recording handlers; order is Register, handler 1, handler 2.
  - `HandleNewConnection_AFailingHandlerDoesNotStopTheNext` — handler 1 throws; handler 2 is still called; no exception escapes.
- [ ] **Step 2: Run** `--filter SerginDlmsBackgroundServiceTests` — expected: FAIL (method missing).
- [ ] **Step 3: Implement** — constructor gains `IEnumerable<IDeviceConnectedHandler> handlers`; the event lambda calls `_ = HandleNewConnectionAsync(e.Connection, stoppingToken)`. `AddDlmsService` needs no change (handlers are registered by the host).
- [ ] **Step 4: Run the whole Sergin.Dlms test project** — expected: all PASS.
- [ ] **Step 5: Commit in the submodule** — `"Let a host react after a connected device is registered"`.

### Task 3: Simulator and test projects; `MeterIdentity`

**Files:**
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Sergin.MeterMinder.DeviceSimulator.csproj` (`Microsoft.NET.Sdk`, `OutputType Exe`; references `Gurux.DLMS`, `Microsoft.Extensions.Hosting`)
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Program.cs` (placeholder `Host.CreateApplicationBuilder(args).Build().Run()` until Task 6)
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/MeterIdentity.cs`, `Meters/MeterType.cs`
- Create: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj` (`Microsoft.NET.Sdk`, xunit, references the simulator; the Connector reference is added in Task 7)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/MeterIdentityTests.cs`
- Modify: `Directory.Packages.props`, `Sergin.MeterMinder.slnx`

**Interfaces:**
- Produces:
  - `public enum MeterType { SinglePhase = 1, ThreePhaseDirect = 3, ThreePhaseCt = 4, ThreePhaseCtPt = 5 }` (FID2 §4.1.1 / Table 11 device codes).
  - `public sealed record MeterIdentity(string Manufacturer, int ManufacturerNumber, MeterType Type, byte FunctionType, int ProductionYear, uint Serial)` with `string LogicalDeviceName`, `byte[] SystemTitle`, `string SerialNumber` (8 digits, device ID 1), `string UtilityDeviceId` (14 digits, device ID 7). Constructor throws `ArgumentOutOfRangeException` for `Serial > 99_999_999`, `FunctionType > 15`, a manufacturer that is not 3 ASCII letters, `ManufacturerNumber` outside 0–99.

- [ ] **Step 1: Create the projects, register them in the slnx, add the package version.** Build: `dotnet build Sergin.MeterMinder.slnx` — expected: success.
- [ ] **Step 2: Write the failing tests** (values from spec §4.1.2 and §4.2.1):
  - `LogicalDeviceName_MatchesTheFid2Example` — `new MeterIdentity("FAR", 12, MeterType.SinglePhase, 7, 2026, 12345678).LogicalDeviceName == "FAR0010712345678"`.
  - `SystemTitle_MatchesTheFid2Example` — same identity, `SystemTitle` equals `46 41 52 01 70 BC 61 4E`.
  - `UtilityDeviceId_IsManufacturerTypeYearSerial` — equals `"12012612345678"`.
  - `Serial_AboveEightDigits_IsRefused` — `99_999_999u + 1` throws `ArgumentOutOfRangeException`.
- [ ] **Step 3: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests --filter MeterIdentityTests` — expected: FAIL to compile.
- [ ] **Step 4: Implement `MeterIdentity`.** System title byte 4 is the device type code, byte 5 is `FunctionType << 4 | serial >> 24`, bytes 6–8 the low 24 bits of the serial.
- [ ] **Step 5: Run** — expected: PASS.
- [ ] **Step 6: Commit** — `"Add the device simulator project and FID2 meter identity"`.

### Task 4: Meter state, load, and the state file

**Files:**
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/MeterState.cs`, `Meters/MeterStateStore.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/MeterStateTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class MeterState { uint Serial; double StartEnergyWh; DateTimeOffset StartedAt; double LoadWatts; TimeSpan ClockOffset; uint InvocationCounter; uint ReceivedInvocationCounter; bool InstallationPushSent; double EnergyWhAt(DateTimeOffset now); DateTimeOffset ClockAt(DateTimeOffset now); }` — mutable properties with public setters (JSON).
  - `public static MeterState MeterState.CreateNew(uint serial, double loadWatts, TimeProvider time)` — load is `loadWatts × (0.9 + 0.2 × r)` where `r` is `new Random((int)serial).NextDouble()`; clock offset 0.
  - `public sealed class MeterStateStore(string path)` with `IReadOnlyDictionary<uint, MeterState> Load()` (empty when the file is missing) and `void Save(IEnumerable<MeterState> states)` (write to `path + ".tmp"`, then `File.Move(..., overwrite: true)`).

- [ ] **Step 1: Write the failing tests:**
  - `EnergyWhAt_GrowsWithLoadAndElapsedTime` — 1000 W from `StartEnergyWh` 0, one hour later → 1000 Wh (± 0.001).
  - `CreateNew_LoadIsWithinTenPercent_AndStableForASerial` — two calls with serial 42 give equal loads, within 900–1100 for 1000 W.
  - `StateStore_RoundTripsCounters` — save two states with counters 17 and 5; load returns them by serial.
  - `StateStore_MissingFile_LoadsEmpty`.
- [ ] **Step 2: Run** `--filter MeterStateTests` — expected: FAIL to compile.
- [ ] **Step 3: Implement** with `System.Text.Json`.
- [ ] **Step 4: Run** — expected: PASS.
- [ ] **Step 5: Commit** — `"Add simulated meter state and its state file"`.

### Task 5: One simulated meter that answers FID2 (the Gurux task)

This is the task that proves approach A. Its test drives the meter with `Sergin.Dlms`'s real client, the same code the Connector uses.

**Files:**
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/Fid2ObjectModel.cs` — builds the 13 objects of the spec's table plus the public association
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/SimulatedMeterServer.cs` — `GXDLMSSecureServer` subclass
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/SimulatedMeter.cs` — socket loop and pushes
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/MeterSecurity.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/SimulatedMeterTests.cs`, `tests/.../Support/TestKeys.cs`, `tests/.../Support/RawHes.cs`

**Interfaces:**
- Consumes: `MeterIdentity`, `MeterState` (Tasks 3–4); `ClientConnection.WaitForFrameAsync` (Task 1) in the test helper.
- Produces:
  - `public sealed record MeterSecurity(byte[] AuthenticationKey, byte[] EncryptionKey, byte[] MasterKey)`.
  - `public sealed class SimulatedMeter(MeterIdentity identity, MeterState state, MeterSecurity security, TimeProvider time, ILogger logger)` with `Task RunAsync(string host, int port, CancellationToken cancellationToken)` — connects once; on connect sends the installation push if `!state.InstallationPushSent` (then sets it), then the connectivity push; then loops: read a wrapper frame, `HandleRequest`, write the reply. Returns when the socket closes or the token is cancelled. No redial here (Task 6).
  - `public static byte[] SimulatedMeter.BuildConnectivityPush(...)`-style helpers are internal; tests observe pushes through the socket.
  - Test helper `RawHes` (tests only): accepts one TCP connection on a loopback port, wraps it in `ClientConnection`, exposes `Task<byte[]> FirstFrameAsync()` and `DeviceContext CreateContext(string deviceId)` built from a `DeviceConfiguration` with `WrapperSettings { SourceAddress = 1, DestinationAddress = 1 }` and `HightLevelSecuritySettings { AuthenticationKey, EncryptionKey, InvocationCounterObjectId = "0-0:43.1.0*255" }`, system title `"SRGHES01"`.

Object model rules (from the spec): management association (SAP 1) is HLS-GMAC with GET on every listed object; public association (SAP 16) has no security and GET on `0-0:42.0.0.255` and `0-0:43.1.0.255` only; anything else answers `object-undefined`. Energy register `1-0:1.8.0.255` has scaler 0 and unit Wh, value `EnergyWhAt(now)` rounded down, read at request time; clock answers `ClockAt(now)`. The server's outgoing invocation counter starts at `state.InvocationCounter` and the receive counter object reflects `state.ReceivedInvocationCounter`; both are written back to `state` after every request. A ciphered request whose counter is not above `ReceivedInvocationCounter` is refused.

Pushes: from logical device 1 to client 102; `push_object_list` is `[LDN attr 2, IPv4 setup 0-0:25.1.0.255 attr 3]` for both pushes; ciphered with general-glo-ciphering under the encryption and authentication keys and the meter's system title. Gurux's `GeneratePushSetupMessages` builds them.

- [ ] **Step 1: Write the failing tests** (each runs one `SimulatedMeter` against one `RawHes`; identity `FAR / SinglePhase / FT 7 / 12345678`):
  - `FirstRun_SendsInstallationThenConnectivityPush_BothCarryingTheLogicalDeviceName` — decipher each frame with `new WrapperMessage(frame, settings)` and read `DataNotificationRequest`; the first element of both is `"FAR0010712345678"`; `state.InstallationPushSent` is then true.
  - `SecondRun_SendsOnlyTheConnectivityPush`.
  - `ManagementClient_ReadsClockDeviceIdAndEnergy` — `context.SendRequestAsync([...three GetRequestNormal...])` succeeds; device ID 1 is `"12345678"`; clock within 2 s of `TimeProvider` now; energy equals `state.EnergyWhAt(now)` floored.
  - `WrongAuthenticationKey_IsRefused_AndTheMeterKeepsRunning` — the client uses a different key; `SendRequestAsync` returns an error; a second context with the right key then succeeds on the same socket.
  - `PublicClient_ReadsReceiveFrameCounter_ButNotEnergy`.
  - `InvocationCounters_AreWrittenBackToState` — after one successful read, `state.InvocationCounter` and `state.ReceivedInvocationCounter` are both above their starting values.
- [ ] **Step 2: Run** `--filter SimulatedMeterTests` — expected: FAIL to compile.
- [ ] **Step 3: Implement** `Fid2ObjectModel.Build(MeterIdentity, MeterState, MeterSecurity, TimeProvider)`, `SimulatedMeterServer`, `SimulatedMeter`. If a Gurux setting needed by a rule above does not exist in 9.0.2609, enforce the rule in the server's `PreRead`/`PreAction` overrides and say so in a code comment.
- [ ] **Step 4: Run** — expected: PASS. Then run the full test project.
- [ ] **Step 5: Commit** — `"Simulate one FID2 meter on Gurux's secure server"`.

### Task 6: The fleet: configuration, startup spread, redial, state saving

**Files:**
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/SimulatorOptions.cs` (+ `SimulatorOptionsValidator`)
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/SimulatorFleet.cs` (`BackgroundService`)
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/DeviceSimulatorServiceCollectionExtensions.cs`
- Modify: `tools/Sergin.MeterMinder.DeviceSimulator/Program.cs`; create `appsettings.json`, `appsettings.Development.json`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/SimulatorFleetTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class SimulatorOptions` bound from section `Simulator`: `ConnectorHost` (`"localhost"`), `ConnectorPort` (4056), `StartupSpreadSeconds` (10), `StateFile` (`"simulator-state.json"`), `RedialDelaySeconds` (5, jitter ±50%), `Security { AuthenticationKey, EncryptionKey, MasterKey }` (hex, 32 chars each, required), `Meters { Count (100), FirstSerial (10000001), Manufacturer ("SRG"), ManufacturerNumber (90), Type (SinglePhase), FunctionType (7), ProductionYear (2026), LoadWatts (1000) }`. Validation failures name the key, e.g. `Simulator:Security:AuthenticationKey must be 32 hex characters.`
  - `public static IServiceCollection AddDeviceSimulator(this IServiceCollection services, IConfiguration simulatorSection)` — options with `ValidateOnStart`, `TimeProvider.System` (`TryAddSingleton`), `MeterStateStore`, and `SimulatorFleet` as hosted service.
  - `SimulatorFleet` loads state, creates missing meters, starts meter *i* after `i × StartupSpreadSeconds / Count` seconds, redials each meter after `RedialDelaySeconds` (with jitter) whenever `RunAsync` returns, and saves state every 30 s and on stop.
  - `appsettings.json` holds no keys; `appsettings.Development.json` holds the FID2 test keys.

- [ ] **Step 1: Write the failing tests** (a `TcpListener` stands in for the Connector):
  - `Fleet_ConnectsEveryMeter` — 3 meters, spread 0; three accepted connections within 5 s.
  - `Fleet_RedialsAfterTheServerDropsTheSocket` — drop one accepted socket; a fourth accept arrives within `RedialDelaySeconds` × 1.5 (set 1 s).
  - `Fleet_SavesStateOnStop` — after stop the state file has 3 entries.
  - `Options_MissingKey_FailsStartNamingTheKey`.
- [ ] **Step 2: Run** `--filter SimulatorFleetTests` — expected: FAIL to compile.
- [ ] **Step 3: Implement**; `Program.cs` becomes `Host.CreateApplicationBuilder(args)` + `AddDeviceSimulator(builder.Configuration.GetSection("Simulator"))`.
- [ ] **Step 4: Run** — expected: PASS.
- [ ] **Step 5: Commit** — `"Run a fleet of simulated meters with redial and saved state"`.

### Task 7: Connector project, options, configuration and identifier providers

**Files:**
- Create: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/Sergin.MeterMinder.Hosts.Connector.csproj` (`Microsoft.NET.Sdk.Worker`; references `Sergin.Dlms.Server`, `Sergin.SharedKernel.Hosts`; `UserSecretsId`)
- Create: `.../Program.cs`, `appsettings.json`, `appsettings.Development.json`, `Properties/launchSettings.json`
- Create: `.../ConnectorOptions.cs` (+ validator), `.../ConnectorServiceCollectionExtensions.cs`
- Create: `.../Identification/ConnectivityPushIdentifierProvider.cs`
- Create: `.../Identification/ConnectorDeviceConfigurationProvider.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Connector/IdentificationTests.cs`, `.../Connector/ConnectorOptionsTests.cs`

**Interfaces:**
- Consumes: `ClientConnection.WaitForFrameAsync` (Task 1); `SimulatedMeter` (Task 5) as the test's meter.
- Produces:
  - `public sealed class ConnectorOptions` bound from `Sergin:Connector`: `Port` (4056), `IdentificationTimeoutSeconds` (10), `ReceiveTimeoutSeconds` (30), `ClientSystemTitle` (8 ASCII characters, required), `AuthenticationKey`, `EncryptionKey` (32 hex each, required). Failures name the key: `Sergin:Connector:ClientSystemTitle must be 8 ASCII characters.`
  - `public static IHostApplicationBuilder AddSerginConnector(this IHostApplicationBuilder builder)` — options with `ValidateOnStart`, then `AddSergin(...).AddDlmsService<ConnectorDeviceConfigurationProvider>(b => b.AddServer<ConnectivityPushIdentifierProvider>(new SerginDlmsServerConfiguration { Name = "meters", Port = options.Port, ReceiveTimeout = … }))`. Task 8 adds its registrations here.
  - `ConnectivityPushIdentifierProvider(IOptions<ConnectorOptions>, ILogger<…>) : IDeviceIdentifierProvider` — waits for the first frame, deciphers it as a Data-Notification with the shared keys, returns the first element (the logical device name, 16 ASCII characters) or a `Result.Error` naming why (timeout, not a Data-Notification, cannot decipher, malformed name).
  - `ConnectorDeviceConfigurationProvider(IOptions<ConnectorOptions>) : IDeviceConfigurationProvider` — `new DeviceConfiguration(ClientSystemTitle) { DeviceId = id, WrapperSettings = { SourceAddress = 1, DestinationAddress = 1 }, HightLevelSecuritySettings = { AuthenticationMethod = HighGMAC, AuthenticationKey, EncryptionKey, InvocationCounterObjectId = "0-0:43.1.0*255" } }`.
  - `Program.cs`: `Host.CreateApplicationBuilder(args)`, `AddServiceDefaults("connector")`, `AddSerginConnector()`, run.

- [ ] **Step 1: Create the project, register it, add the test project's reference.** Build — expected: success.
- [ ] **Step 2: Write the failing tests:**
  - `Identifier_ReturnsTheLogicalDeviceName_FromTheFirstPush` — a `SimulatedMeter` dials a `SerginServerListener`-backed `ClientConnection`; identity `SRG / SinglePhase / FT 7 / 10000001`; the provider returns `"SRG0010710000001"`.
  - `Identifier_TimesOut_WhenNoPushArrives` — a raw `TcpClient` that sends nothing; error result within timeout + 1 s.
  - `Identifier_RefusesAFrameItCannotDecipher` — meter with a different encryption key.
  - `ConfigurationProvider_BuildsWrapperHlsGmacConfiguration` — asserts the fields above.
  - `Options_BadSystemTitle_FailsStartNamingTheKey`.
- [ ] **Step 3: Run** `--filter "IdentificationTests|ConnectorOptionsTests"` — expected: FAIL.
- [ ] **Step 4: Implement.**
- [ ] **Step 5: Run** — expected: PASS.
- [ ] **Step 6: Commit** — `"Add the Connector host with push-based meter identification"`.

### Task 8: First-contact read, online meters, end-to-end with 5 meters

**Files:**
- Create: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/Reading/FirstContactReader.cs`
- Create: `.../Reading/MeterReading.cs`, `.../Reading/OnlineMeters.cs`
- Modify: `.../ConnectorServiceCollectionExtensions.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/FirstContactTests.cs`, `.../Support/ConnectorAndFleet.cs`

**Interfaces:**
- Consumes: `IDeviceConnectedHandler` (Task 2); `IDeviceContextProvider.Get` and `DeviceContext.SendRequestAsync` (existing); `AddDeviceSimulator` (Task 6); `AddSerginConnector` (Task 7).
- Produces:
  - `public sealed record MeterReading(string LogicalDeviceName, DateTimeOffset MeterClock, string SerialNumber, long EnergyWh, DateTimeOffset ReadAtUtc)`.
  - `public sealed class OnlineMeters` (singleton): `void Connected(DeviceConnection connection)`, `void Read(MeterReading reading)`, `void Failed(string logicalDeviceName, string step, string error)`, `int OnlineCount` (registered connections with `IsConnected`), `IReadOnlyCollection<MeterReading> LastReadings`, `IReadOnlyCollection<(string LogicalDeviceName, string Step, string Error)> Failures`. Publishes observable gauge `connector.meters.online` on `Meter("Sergin.MeterMinder.Connector")`; logs `Meters online: {Count}` when the count changes.
  - `FirstContactReader : IDeviceConnectedHandler` — `Connected`, then one `SendRequestAsync` with three `GetRequestNormal`s (clock class 8 attr 2, `0-0:96.1.0.255` class 1 attr 2, `1-0:1.8.0.255` class 3 attr 2), parse, `Read` and log the values; on error `Failed(id, "associate-and-read", message)`. Never closes the connection.
  - Test helper `ConnectorAndFleet` — builds and starts a Connector host and a simulator host in-process on a free loopback port with given meter count, keys and options overrides; `Task WaitForAsync(Func<OnlineMeters, bool>, TimeSpan)`; `IAsyncDisposable`.

- [ ] **Step 1: Write the failing tests:**
  - `FiveMeters_AreIdentifiedAndRead` — within 20 s, `LastReadings` has 5 distinct names, each with `SerialNumber` equal to its name's last 8 characters and `EnergyWh >= 0`; `OnlineCount == 5`.
  - `MeterWithWrongKeys_IsRefusedAtIdentification_AndOthersAreRead` — 4 good meters plus a second fleet of 1 meter with a wrong authentication key. Policy 3 authenticates the push too, so that meter fails identification (its connection is closed and the reason logged) rather than failing the read: 4 readings, `OnlineCount == 4`, the Connector still running.
  - `BackToBackPushes_OnFirstRun_StillIdentifyAndRead` (Review Focus 1) — fresh state file, 3 meters, spread 0.
  - `SilentConnection_IsClosedAfterTheTimeout_AndOthersStillServed` (Review Focus 2) — identification timeout 1 s; a raw socket that sends nothing is closed by the server within 3 s; a simulated meter connecting afterwards is read.
  - `IdleConnection_OutlivesTheReceiveTimeout` (Review Focus 3) — `ReceiveTimeoutSeconds = 1`; 5 s after the read, `OnlineCount` is still 1.
- [ ] **Step 2: Run** `--filter FirstContactTests` — expected: FAIL.
- [ ] **Step 3: Implement** and register `OnlineMeters` and `FirstContactReader` (as `IDeviceConnectedHandler`) in `AddSerginConnector`.
- [ ] **Step 4: Run** the whole test project — expected: all PASS.
- [ ] **Step 5: Commit** — `"Read each meter on first contact and track online meters"`.

### Task 9: Restarts on either side

**Files:**
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/RestartTests.cs`
- Modify (only if a test fails): the file the failure points to, within Tasks 5–8's files

**Interfaces:**
- Consumes: `ConnectorAndFleet` (Task 8), which needs `RestartConnectorAsync()` and `RestartSimulatorAsync()` (add them here: stop and rebuild one host, same port and state file).

- [ ] **Step 1: Write the tests:**
  - `SimulatorRestart_MetersAreReadAgain_WithoutReplayRejection` (Review Focus 5) — 3 meters read; restart the simulator; within 20 s each meter has a second reading and `Failures` is empty.
  - `ConnectorRestart_MetersRedialAndAreReadAgain` (Review Focus 4) — 3 meters read; restart the Connector; within `RedialDelaySeconds` + 20 s all 3 are read by the new instance, no failures.
- [ ] **Step 2: Run** `--filter RestartTests`. Expected: PASS if Tasks 5–8 are right. If one fails, fix the cause in the owning file and rerun.
- [ ] **Step 3: Commit** — `"Cover restarts of the simulator and the Connector"`.

### Task 10: Compose, docs, load check

**Files:**
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Dockerfile`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/Dockerfile`
- Modify: `docker-compose/docker-compose.yml` (services `sergin.connector` and `sergin.device-simulator`, both `profiles: [simulator]`; Connector exposes 4056 and sends OTLP to the dashboard; keys from `docker-compose/.env` variables `SERGIN_METER_AUTH_KEY`, `SERGIN_METER_ENC_KEY`, `SERGIN_METER_MASTER_KEY`, blank by default)
- Modify: `docker-compose/.env` (the three variables, empty, with a comment pointing at FID2 §17.2 for test values)
- Create: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md` — how to run both with `dotnet run`, with Compose, and the manual load check
- Modify: `.claude/CLAUDE.md` — Overview and Commands: the Connector, the simulator, their ports, the new test project; `src/Libraries/Dlms` gains the two seams
- Modify: `src/Modules/DeviceManagement/CLAUDE.md` only if it claims nothing talks to devices

- [ ] **Step 1: Write the Dockerfiles and Compose services.** Verify: `docker compose -f docker-compose/docker-compose.yml --profile simulator config` — expected: both services listed, no errors.
- [ ] **Step 2: Write the README**, including the load check exactly as the spec states it: 100 meters; all identified and read within 60 s of the last dial-in; zero failures; all 100 still online after 30 minutes (check `connector.meters.online` on the Aspire dashboard at http://localhost:18888).
- [ ] **Step 3: Run the load check once** with `dotnet run` for both (simulator `Meters:Count=100`, `StartupSpreadSeconds=10`). Record the result (time to 100 read, failures, online count at 30 minutes) in the README under "Last run".
- [ ] **Step 4: Full verification** — `dotnet build Sergin.MeterMinder.slnx` (no warnings), `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests`, `dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj` — all PASS.
- [ ] **Step 5: Commit** — root repo: docs, Compose, and the submodule pointer at the `connector-hooks` tip — `"Run the Connector and simulator in Compose; document the load check"`. Pushing the submodule branch and opening the Sergin.Dlms PR happens after the user confirms.
