# Connector panels on DeviceManagement pages — design

Date: 2026-12-17. Modules: SharedKernel (submodule), Connector (`cn`), DeviceManagement (`dm`).
Builds on the Connector module design (`2026-12-03-connector-module-design.md`) and the device standards and model
profiles design (`2026-12-09-device-standards-and-model-profiles-design.md`).

This is step 1 of 3. Steps 2 (firmware versions) and 3 (firmware object lists) get their own designs. What is already
decided for them is under "Decided for later".

Interactive mockup of this step (before and after, three screens):
https://claude.ai/artifact/AKxzWzg2xnWnKeVVWa6XPR

## Intent

An operator defines a meter type in DeviceManagement: manufacturer, device model, device. The settings the Connector
needs to talk to that meter (standard, connection profile, keys, logical name, system title) live on other pages, under
the Connector menu. The operator moves between two pages for one device and two pages for one model.

The goal is **one page to edit everything**. The operator opens a device or a device model in DM and edits its
connection settings there.

The goal is not that DM owns the data. The Connector stays the owner of every connection setting. Only the screen
moves.

## Goals

1. The DM device detail page shows a **Connection** panel with the device profile: status and pending reason, logical
   name, system title, effective connection profile, the three keys, and where each value comes from (Own, From model,
   Not set, Derived), the push counter and the last read.
2. From that panel the operator edits the device profile, sets and clears keys, and clears the own connection profile.
   This uses the existing Connector commands.
3. The DM device model detail page shows a **Connection** panel with the model profile: standard, connection profile,
   default keys, and how many live devices inherit the keys. The operator edits it and sets and clears default keys
   from there.
4. SharedKernel gets a general way for one module to add a panel to another module's generated detail view, without
   the two modules referencing each other's types.
5. The Connector lists of device profiles and model profiles stay. They are the fleet view of readiness and they keep
   Sync and Schedule. A row opens the DM page.

## Non-goals

- Moving any data from `cn` to `dm`. No new events, no new copies.
- Firmware versions and object lists (steps 2 and 3).
- Changing connection profiles. They keep their own pages under Connector.
- Changing the COSEM page. The device detail keeps its "COSEM commands" link.
- Panels on the DM list pages (for example a readiness column on the device list).

## Anti-goals

These would make the change a failure even if it works:

- A key value leaves `cn`: in an event, in a DM table, in DM's audit log, in a log line or in rendered HTML.
- DM code learns about Connector concepts. DM's view configuration stays free of `cn` types, texts and permissions.
- The panel weakens a permission check. Each action checks the same `cn` permission as today, and device profile
  actions now also check it on the device's scope (section 2a).
- A second readiness rule. The panel shows the stored status; `DeviceProfileReadiness.Evaluate` stays the only rule.

## Constraints

- `Hosts.All` composes both modules and renders the pages. `Hosts.Connector` has no UI and is not affected.
- `cn` already references DM's `Application.Contracts` (Sync calls DM's queries in process). DM does not reference `cn`.
- DM pages are generated views (`SerginGeneratedDetailView`, `SerginGeneratedChildDetailView`). Slots are set only by the
  owning module's `IAggregateViewConfiguration`. The child detail view has no slots today.
- SharedKernel is a submodule. Its change is a PR in its own repo, merged first, then the pointer bump here.
- Every visible text is a `TextDefinition` or `FieldText`. Panels are `MudPaper`. No `@code` blocks. Blazor injects
  `ISerginDispatcher`.
- Keys are write-only and protected with Data Protection purpose `Sergin.Connector.MeterKeys`. Pages show "set" or
  "not set" only.

## Approaches

| | Approach | Trade-off | Outcome |
|---|---|---|---|
| A | `cn` contributes panels to `dm` pages through a new SharedKernel extension point. Data stays in `cn`. | One SharedKernel PR. Operators need `cn` permissions to see and edit the panel. | **Chosen.** |
| B | Move profile data to `dm`. `dm` publishes changes, `cn` keeps a projection. | Two copies of every field, key ciphertext in events, readiness and fan-out split across modules, meter-written state still in `cn`. Much more work for the same screen. | Rejected: the goal is one page, not DM ownership. |
| C | `dm` pages only link to the `cn` pages, as "COSEM commands" does today. | Cheapest, but still two pages. | Rejected: fails the goal. |

The user picked A after confirming the goal is one page for editing, not DM as the source of truth.

## Design

### 1. SharedKernel: detail panels

A **detail panel** is a component that a module registers for another module's detail view, by a string key.

- **Key.** The owning view declares a key: `view.PanelKey("dm.device")` on `AggregateViewBuilder<TRoot>`, and
  `child.PanelKey("dm.device-model")` on the child builder. A view without a key takes no panels.
- **Registration.** The contributing module declares its panels in a class implementing a new
  `IDetailPanelConfiguration`, found by the same assembly scan that finds `IAggregateViewConfiguration<T>` in each
  module's UI assembly (`AggregateViewSource.FromAssembly`; tests use `FromTypes`). No DI line in the module.

```csharp
internal sealed class ConnectorPanels : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels)
    {
        panels.For(DeviceManagementPanelKeys.Device).Add<DeviceConnectionPanel>(order: 100);
        panels.For(DeviceManagementPanelKeys.DeviceModel).Add<DeviceModelConnectionPanel>(order: 100);
    }
}
```

- Several panels per key render by `order`, then by declaration order. `AggregateViewRegistry` collects them per key.
- **Start-up check.** `AggregateViewGuard` refuses start when a panel names a key that no view declares, or when two
  views declare the same key, with a message naming the panel and the key.
- **Rendering.** `SerginGeneratedDetailView` renders the panels for its key after the `DetailEntities` slot and before the
  child sections. Each panel is a `DynamicComponent` keyed by record id.
- **The child view needs more.** `SerginGeneratedChildDetailView` has no slots, no child sections and no generation
  counter, and its shell `SerginEntityDetailView` has only `Fields` and `HeaderActions`. The SharedKernel PR adds an
  `Entities` area to `SerginEntityDetailView`, renders the panels there, and adds a generation counter that the child
  view's Reload (and its transitions) bump.
- **Parameters.** A panel gets a `SerginDetailPanelContext`: `RecordId` (Guid), `ParentId` (Guid?, set for a child
  view), and `Generation`. Generation changes on the header's Reload and also after transitions, property sets and
  moves on the root view, so a panel reloads more often than on Reload alone. That is expected.
- **The panel owns its data.** It loads through `ISerginDispatcher`, checks its own permission and renders nothing when
  the user lacks it. The host view does not wait for panels. Each panel sits in an `ErrorBoundary` that shows a short
  error line, so a failing panel does not break the view. Nothing in SharedKernel uses `ErrorBoundary` yet; this is the
  first.
- **Where the key strings live.** DM declares them as constants in its `Application.Contracts`
  (`DeviceManagementPanelKeys.Device`, `.DeviceModel`), which `cn` already references. *(My call; a plain string
  duplicated in both modules would also work.)*

### 2. Connector: device panel (`dm.device`)

`DeviceConnectionPanel` in `Connector.Presentation.Blazor/DeviceProfiles/Components/`.

- Loads the device profile by DM device id through a new `GetDeviceProfileByDeviceIdQueryCommand`, returning the same
  `DeviceProfileQueryResponse` as the detail today. (The COSEM page's `GetCosemPageQueryCommand` has another shape and
  is not reused.)
- **Header:** title "Connection", caption "From Connector", status chip (`DeviceProfileStatusValue`), the pending reason
  in an alert below the header while Pending.
- **Body:** a dense table: setting, effective value, where it comes from. Rows: standard (from the model), logical name,
  system title (Derived under FID2), connection profile (with a link to the connection profile page), encryption,
  authentication and master key ("set"/"not set"), highest push counter, last read.
- **Actions** (each shown only to holders of its permission):
  - Edit connection → `UpdateDeviceProfileCommand` in a dialog. `permission.cn.devices.update`.
  - Set keys → the existing `SetKeysDialog`, with its 412 handling. `permission.cn.devices.keys`.
  - Clear key, Clear connection profile → the existing commands. Same permissions as today.
  - History → the profile's audit in a dialog (`GetAudit`). `permission.cn.devices.read`. *(My call: the old detail page
    showed the audit and the redirect would otherwise lose it.)*
- **Not opened yet:** no profile for the device yet (the `dm.device.created.v1` event is not consumed yet). The panel says
  "Connector profile not opened yet. It opens when the Connector receives the new device." with a Reload button.
- **No permission:** without `permission.cn.devices.read` the panel renders nothing.

### 2a. Scope check on device profile actions

Device profiles are unscoped, so the pipeline passes a `cn` right held in any scope. On a scoped DM device page that
would let an operator with `permission.cn.devices.keys` only in scope A set keys on a device in scope B. The user chose
to close this, the same way the COSEM page does (`CosemRequestCheck`, `Cosem.NotPermittedOnScope`).

- `UpdateDeviceProfileCommand`, `SetDeviceKeysCommand`, `ClearDeviceKeyCommand` and
  `ClearDeviceConnectionProfileCommand` check their right again on the **current scope**: the scope DM's device read
  reaches the device through. A right held only in another scope is refused with a new error
  `DeviceProfiles.NotPermittedOnScope`.
- The new `GetDeviceProfileByDeviceIdQueryCommand` and the device profile audit read check `permission.cn.devices.read`
  the same way. *(My call: a read that shows key state and readiness follows the same rule.)*
- Share one check with COSEM: extract the scope check from `CosemRequestCheck` into a device profile scope check that
  both use. *(My call.)*
- The Connector list pages send the same commands (for example Clear connection profile as a row action), so they get
  the same check. A user who sees a row but lacks the right in its device's scope is refused with the new error.
- Model profiles are not affected: the model catalog is global.
- Tests: each of the four commands and the two reads is refused with a right held only in another scope, and passes with
  the right in the device's scope.

### 3. Connector: model panel (`dm.device-model`)

`DeviceModelConnectionPanel` in `Connector.Presentation.Blazor/DeviceModelProfiles/Components/`.

- Loads the model profile by DM model id (`RecordId`; `ParentId` is the manufacturer and is not needed) through a new
  `GetDeviceModelProfileByDeviceModelIdQueryCommand`, returning `DeviceModelProfileQueryResponse`. That response already
  carries `DeviceCount` (M below).
- **Body:** standard, connection profile (or "the default"), and each default key "set"/"not set".
- **Inherit count:** "N of M devices inherit these keys". N counts live device profiles on the model with no own key of
  at least one kind; M counts live device profiles on the model. *(My call on the exact count rule.)* It warns before a
  key change resets push counters.
- **Actions:** Edit connection → `UpdateDeviceModelProfileCommand` in a dialog
  (`permission.cn.device-model-profiles.update`). Set default keys → the existing `SetDefaultKeysDialog`
  (`permission.cn.device-model-profiles.keys`). Clear default key → the existing command. History → audit dialog.
- **No model profile yet:** same "not opened yet" message as the device panel. A model without a record is Generic with
  no defaults, so the message adds that.

### 4. Connector: existing pages

- **Lists stay** (`/cn/device-profiles`, `/cn/device-model-profiles`), with Sync, Schedule… and Schedules.
- **Detail routes become redirects.** `/cn/device-profiles/{id}` loads the profile and navigates (replace) to
  `/dm/devices/{dmDeviceId}`. `/cn/device-model-profiles/{id}` navigates to
  `/dm/manufacturers/{manufacturerId}/models/{dmModelId}`; the manufacturer id comes from `cn.device_model`. A profile
  that is gone shows the usual not-found. When the copy has no row for the model (so no manufacturer id), the redirect
  goes to the model profiles list with a snackbar saying the model is not known to the Connector yet and Sync fixes it.
  *(My call.)* The list keeps the same detail route, so rows reach the DM page through the
  redirect and the generated list needs no change.
- **Edit routes** (`.../{id}/edit`) redirect the same way. Editing happens in the panel dialogs.
- **Nav captions** stay as they are. *(My call: the menu reorder of 7e768e9 stays.)*
- The keys slots (`DeviceProfileKeysSlot`, `DeviceModelProfileKeysSlot`) are no longer shown on a page. Their content
  moves into the panels; delete them when nothing uses them.

### 5. DeviceManagement

Two lines: `view.PanelKey(DeviceManagementPanelKeys.Device)` in `DeviceViewConfiguration`, and
`child.PanelKey(DeviceManagementPanelKeys.DeviceModel)` in `ManufacturerViewConfiguration`. Nothing else in DM changes.

### 6. Tests

- SharedKernel: a view with a key renders registered panels in order, with the context; a view without a key renders
  none; a failing panel does not break the view.
- Connector (`IntegrationTests.All/Connector/`, bUnit or the existing page test style):
  - The device page shows the panel for a holder of `cn` read and nothing without it.
  - Each action is hidden without its permission.
  - "Not opened yet" for a device without a profile.
  - Redirects from the old detail and edit routes for both profile kinds.
  - The model panel's inherit count.
  - No rendered markup contains a key value (assert on a known test key's hex).

### Rollout

1. SharedKernel PR: detail panels.
2. MeterMinder PR: pointer to the SharedKernel branch, DM panel keys, `cn` panels, redirects, tests, docs (`Connector`
   and `DeviceManagement` CLAUDE.md, `docs/architecture/blazor-ui.md` for detail panels).

SharedKernel does not build alone, and the generated-view tests live in
`tests/Sergin.MeterMinder.IntegrationTests.All/Aggregates/` (no bUnit in the repo). So the SharedKernel tests are written
there, in the MeterMinder PR. Both PRs are reviewed together and merged in order: SharedKernel first, then the pointer
bump to its merged commit, then MeterMinder. This is the same pattern as SharedKernel #66 with MeterMinder #98.
*(My call.)*

## Decided for later

From the same conversation. Not built in step 1.

- **Step 2, firmware versions.** DM owns firmware versions as catalog data under the device model: version text and
  release date. `cn` copies them by events, like models. Each firmware can override the connection part (standard,
  connection profile, default keys). Effective value: device, then firmware, then model, then system default.
- **A device's firmware** has two values: *expected* (the operator sets it on the DM device) and *reported* (the
  Connector reads the meter's active firmware identifier, FID2 `1-0:0.2.0.255`, on first contact). The reported value
  wins for choosing the profile once known. A mismatch, or a reported version not defined on the model, shows a warning
  on the device. The reported value is `cn` state, shown in the device panel.
- **Step 3, firmware object lists.** One store per firmware in `cn`, filled three ways: promote a device's Discover result,
  import a manufacturer file, edit by hand. The COSEM page then uses the device's own discovered list, else its
  firmware's list, else the standard's catalog.
- Firmware panels appear on a DM firmware detail page through the same detail panel mechanism.

## Left to the builder

- Whether to reuse an existing lookup query or add the two by-DM-id queries.
- Dialog vs. generated form in a dialog for Edit connection.
- The exact SharedKernel type and method names above, if a better fit appears in the code.
- Text keys for the new texts, following each module's text categories.
