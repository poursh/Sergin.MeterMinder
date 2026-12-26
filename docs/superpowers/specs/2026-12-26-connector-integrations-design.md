# One assembly per manufacturer in the Connector: design

Date: 2026-12-26. Status: approved 2026-12-26.
Modules: Connector (`cn`). Also `Hosts.All`, `Hosts.Connector` and both test projects.
Builds on `2026-12-25-goldcard-dcu-listener-design.md`.

## Intent

Goldcard code is spread over the Connector's Domain, Infrastructure and texts. The user wants each manufacturer or device
family in an assembly of its own, and hosts put together from the ones they need. Device standards are found by reading
those assemblies, for FID2 as well as Goldcard. Ready-made operations per model come next and need a place to live.

## Goals

- A new manufacturer is one new project and one line in one list. Core projects change only when a device needs something
  `IDeviceStandard` cannot express.
- FID2 and Goldcard each have an assembly. Neither references the other.
- The Connector host chooses which manufacturers' listeners it opens.
- Devices, pages, configuration keys and stored data behave as they do today.

## Non-goals

- Several standards on one device model. Many standards are available, and each model picks one (decided by the user).
- A standard per firmware version, and ready-made operations per model.
- Loading DLLs from a folder, or adding a manufacturer without a build.
- Splitting the device simulator or the Development seed by manufacturer.

## Anti-goals

- Hosts.All and the Connector host knowing different standards.
- A device silently treated as Generic because its standard is not loaded.

## Approaches

- **A. Move the Goldcard listener only.** Smallest change, but standards stay in Domain behind an enum, so every
  manufacturer still changes core. This was the first recommendation.
- **B. Move listener and standard, and find standards by scanning named assemblies. (Chosen by the user.)** The enum becomes
  a text value and the static lookup becomes an injected registry. It touches many files once.
- **C. B, but scan a folder for DLLs.** No list to maintain, but a missing DLL goes unnoticed and any DLL in the folder runs.

## Design

### Projects

```text
src/Modules/Connector/Integrations/
  Sergin.MeterMinder.Connector.Integrations.Fid2       standard, request catalog, object list, display name
  Sergin.MeterMinder.Connector.Integrations.Goldcard   standard, display name, listener and its options
```

- An integration may reference the Connector's Domain, Application.Configurations and Infrastructure. Fid2 needs no
  Infrastructure.
- Only the composition root `Sergin.MeterMinder.Connector`, a host or a test references an integration. A test checks this.
- `Generic` stays in Domain: it is the standard of a model with no profile. The port 4056 listener stays in Infrastructure,
  because Generic devices use it too.
- The clock entries and the clock object, which Goldcard borrows from FID2 today, move to a shared class in Domain. The
  order of FID2's catalog does not change.

### Finding the standards

- `ConnectorIntegrations.Assemblies` in the composition root is the one list. `ConnectorModule` reads it, and both hosts
  compose `ConnectorModule`, so they cannot differ.
- `DeviceStandardRegistry` is a singleton built from Domain's `Generic` and every concrete `IDeviceStandard` in those
  assemblies, internal types included. A standard needs a parameterless constructor.
- Startup fails, naming the type or code, when a standard cannot be created, a code is used twice or a code is badly formed.
- The registry offers `Get`, `TryGet`, `All` in a fixed order (Generic first, then by code), `CatalogOf` and `ObjectsOf`. It
  replaces the static `DeviceStandards`. Validators, handlers, repositories, the dev seeder and Blazor components inject it.

### The standard's code

- `DeviceStandardCode` becomes an immutable text value with ordinal equality: lower-case words joined by dashes. Core
  declares `generic` only.
- `cn.device_model_profile.standard` is already text with these values. There is no migration.
- Entity Framework reads and writes the text as it is. The SQL reads stop removing the dash.
- Asking the registry for an unknown code throws and names the code. It never falls back to Generic.
- `UpdateDeviceModelProfileCommand` refuses an unknown code as a validation error, as it refuses an unknown enum value today.
- In the WebApi contracts the standard becomes its stored text. No host runs that API today.

### Startup check of stored codes

Each host reads the distinct standards of live model profiles and stops when no loaded standard has one, naming the codes.
Hosts.All checks after its migrations. The Connector host checks after `ConnectorSchemaCheck`, and only when it uses the
database. A database that cannot be read then is logged as a warning and does not stop the host, as today. So taking an
integration out of the list while models still use it is noticed at start, not at the first device.

### Texts

- Each integration declares its standard's display name, and `ConnectorModule` registers the assembly as a text source.
  `IDeviceStandard` names the text's key, since Domain cannot see `TextDefinition`. Startup fails when that text is missing.
- One name per standard replaces the two enum text sets, on the model profile and on the device profile.
- The error "Goldcard DCU is only for gateway/DCU models." becomes a core text that takes the standard's name.
- These texts get new keys, so translations saved for the old keys no longer apply and the English text shows until they are
  translated again.

### Listeners

```csharp
builder.AddConnectorWorker();
builder.AddConnectorListener(listeners => listeners.AddGoldcard());
```

- `AddConnectorListener` takes an optional callback with a small public builder that adds one more listener to the same
  server process. Presence, request sending and slots stay shared. Without a callback only port 4056 opens.
- `AddGoldcard()` lives in the Goldcard assembly with the login identifier, the link, the frames, the options and their
  validator. It opens nothing unless `Sergin:Connector:Goldcard:Enabled` is true.
- Keys, defaults, log event names, the port-conflict check and exit code 1 on a failed bind stay as they are.
- The few Infrastructure types a listener needs become public. Core does not name an integration in `InternalsVisibleTo`.

### Other places that name a manufacturer

- The device panel's check for FID2 becomes `DerivesSystemTitle`.
- The SQL list of password standards comes from the registry.
- The Development seed stays in Infrastructure. It finds `fid2` and `goldcard-dcu` in the registry by code and stops start
  when one it needs is not loaded.

## Proof

- Existing tests pass with changes only to how they get a standard or a Goldcard listener.
- New tests cover: discovery, a duplicate code, a standard that cannot be created, an unknown code on read and on update, the
  startup check in both hosts, the reference rule, and Goldcard enabled and disabled.
- A live check in Docker Compose: FID2 meters, the FID2 gateway and the Goldcard DCU with its meters reach Ready and answer
  a clock read. The model dialog lists Generic, FID2 and Goldcard DCU.
- The Connector's CLAUDE.md, `docs/architecture/hosts.md`, the host README and the project list are updated.

## Delivery

Two pull requests, each working alone:

1. The registry, the text code, the startup check, and the FID2 and Goldcard assemblies with their standards.
2. The listener builder, and the Goldcard listener moved into its assembly.

## Calls made here, not asked for

1. Names under `Connector.Integrations.<Name>`, not `Infrastructure.Dlms.Integration`: they carry the manufacturer, and they
   hold more than infrastructure.
2. One list in the composition root rather than one per host. The Connector host chooses listeners, not standards.
3. A stored code that nothing loaded knows stops both hosts, the UI included.
4. New text keys, with the loss of saved translations described above.
5. Goldcard's parts of the simulator and of the Development seed stay where they are.

## Left to the builder

Class and file names inside the projects, how Dapper reads the code, exact texts, and where shared test helpers live.
