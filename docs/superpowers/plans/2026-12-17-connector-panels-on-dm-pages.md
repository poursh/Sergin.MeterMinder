# Connector panels on DM pages Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Operators edit a device's and a device model's Connector settings on the DeviceManagement detail pages, through panels the Connector contributes.

**Architecture:** SharedKernel gets *detail panels*: a view declares a string key, another module's UI assembly declares components for that key (`IDetailPanelConfiguration`, found by the same assembly scan as view configurations), and the generated detail views render them. The Connector contributes a device panel and a model panel that load their own data through new by-DM-id queries. Device profile actions also check the caller's right on the device's scope. The old Connector detail and edit routes redirect to the DM pages.

**Tech Stack:** .NET 10, Blazor Server, MudBlazor 9, MediatR via `ISerginDispatcher`, FluentValidation, EF Core + Dapper on PostgreSQL, xUnit integration tests (`SerginWebApiFactory<Program>`, Docker).

**Spec:** `docs/superpowers/specs/2026-12-17-connector-panels-on-dm-pages-design.md`

## Global Constraints

- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Write code that passes analysis first time.
- `.razor` holds markup only; C# goes in `.razor.cs`. No `@code` blocks.
- Blazor components inject `ISerginDispatcher`, never `ISender` or `IMediator`.
- Every visible text is a `TextDefinition` or `FieldText`. Panels are `MudPaper` (`Outlined="true" Elevation="0"`).
- New ids use `Guid.CreateVersion7()`.
- Every write command has a validator next to its handler.
- Key values never appear in events, logs, rendered HTML or DM tables. Pages show "set"/"not set" only.
- DM code references no Connector type, text or permission.
- SharedKernel is a submodule: its changes are committed inside `src/SharedKernel` on branch `feature/detail-panels`, and the MeterMinder branch points at that commit. SharedKernel does not build alone: build and test through `Sergin.MeterMinder.slnx`.
- Build: `dotnet build Sergin.MeterMinder.slnx`. Tests: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~<Class>"` (needs Docker Desktop running).
- No `Co-Authored-By: Claude` trailer on commits.

## Review Focus

1. **A user who reaches the device but holds the `cn` right only in another scope** opens the device page. Expected: the DM page works and the panel says the user may not see Connector settings in this scope. It never throws and never shows profile data. Test in Task 6.
2. **Set keys after the meter pushed** (each accepted push bumps `row_version`). Expected: the panel passes the version it loaded, and the dialog's existing 412 path reloads the version and keeps what was typed. Test in Task 6.
3. **A panel query fails** (DM unavailable, exception). Expected: one error line in the panel, and the DM page's fields and actions still render. Test in Task 2.
4. **An old bookmarked `/cn/device-profiles/{id}` for a retired profile.** Expected: the usual not-found, no redirect loop. Test in Task 8.
5. **A key's hex in markup.** Expected: no rendered page or panel contains a stored key's hex, before or after Set keys. Test in Task 6.

---

### Task 1: SharedKernel: declare detail panels

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Aggregates/Configuration/IDetailPanelConfiguration.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Aggregates/Configuration/DetailPanelBuilder.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Aggregates/Model/DetailPanelView.cs`
- Modify: `.../Aggregates/Configuration/AggregateViewBuilder.cs` (add `PanelKey`), `.../Configuration/ChildViewBuilder.cs` (add `PanelKey`)
- Modify: `.../Aggregates/Model/AggregateViewModel.cs`, `.../Model/ChildViewModel.cs` (add `string? PanelKey = null`, last optional parameter)
- Modify: `.../Aggregates/AggregateViewModelJoin.cs`, `.../ChildViewModelJoin.cs` (carry the key)
- Modify: `.../Aggregates/AggregateViewSource.cs` (also collect panel configuration types)
- Modify: `.../Aggregates/AggregateViewRegistry.cs` (run panel configurations, `PanelsFor`)
- Modify: `.../Aggregates/AggregateViewGuard.cs` (key checks)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Aggregates/DetailPanelRegistryTests.cs`, probe types in `tests/.../Aggregates/DetailPanelProbes/`

**Interfaces:**
- Produces:
  - `public interface IDetailPanelConfiguration { void Configure(DetailPanelBuilder panels); }`
  - `public sealed class DetailPanelBuilder { public DetailPanelKeyBuilder For(string key); }` and `public sealed class DetailPanelKeyBuilder { public DetailPanelKeyBuilder Add<TComponent>(int order = 0) where TComponent : IComponent; }`
  - `public sealed record DetailPanelView(string Key, Type Component, int Order, Type Configuration);`
  - `AggregateViewBuilder<TRoot>.PanelKey(string key)` and `ChildViewBuilder<TRoot, TChild>.PanelKey(string key)`, both returning the builder.
  - `AggregateViewModel.PanelKey` and `ChildViewModel.PanelKey` (`string?`).
  - `AggregateViewSource.PanelConfigurationTypes` (`IReadOnlyCollection<Type>`); `FromAssembly` and `FromTypes` fill it.
  - `AggregateViewRegistry.PanelsFor(string? key) : IReadOnlyList<DetailPanelView>`, sorted by `Order`, then declaration order; empty for null or unknown keys.

- [x] **Step 1: Write the failing tests** in `DetailPanelRegistryTests`. Build the registry the same way `AggregateViewRegistryTests` does, with `AggregateViewSource.FromTypes(...)` over probe types:
  - `PanelsFor_returns_declared_panels_in_order`: a probe view with `PanelKey("probe.plain")` and a probe panel configuration adding `ProbePanelB` (order 200) and then `ProbePanelA` (order 100). Assert `PanelsFor("probe.plain").Select(p => p.Component)` equals `[ProbePanelA, ProbePanelB]`.
  - `Child_view_carries_its_panel_key`: a child declared with `PanelKey("probe.child")`. Assert that `registry.Find(root).Children.Single().PanelKey == "probe.child"`.
  - `Panel_for_undeclared_key_refuses_build`: a panel for `"probe.missing"`. Assert that `Build` throws `InvalidOperationException` and the message contains both `"probe.missing"` and the panel's type name.
  - `Same_key_on_two_views_refuses_build`: two views declare `"probe.dup"`. Assert that it throws and the message contains `"probe.dup"`.
  - `PanelsFor_unknown_or_null_key_is_empty`.
- [x] **Step 2: Run** `dotnet test ... --filter "FullyQualifiedName~DetailPanelRegistryTests"`. Expected: the build fails because the types don't exist.
- [x] **Step 3: Implement** the interfaces above.
  - A panel configuration needs a parameterless constructor and is created with `Activator.CreateInstance(type, nonPublic: true)`, the same way `Run` creates view configurations.
  - The guard checks run inside `Build`, after the models are joined, in a new `AggregateViewGuard.EnsurePanelKeys(models, panels)`. Use messages like the existing guard ones.
- [x] **Step 4: Run** the same filter, plus `AggregateViewRegistryTests` and `AggregateViewGuardTests`. Expected: all PASS.
- [x] **Step 5: Commit** inside `src/SharedKernel` on `feature/detail-panels` ("Declare detail panels for generated detail views"). Then commit the test files and the pointer in the worktree.

### Task 2: SharedKernel: render detail panels

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Aggregates/SerginDetailPanelContext.cs`
- Create: `.../Aggregates/Views/Parts/SerginDetailPanels.razor` + `.razor.cs`
- Modify: `.../Views/SerginEntityDetailView.razor` + `.razor.cs` (add `[Parameter] public RenderFragment? Entities`, rendered after `SerginDetailFields`)
- Modify: `.../Aggregates/Views/SerginGeneratedDetailView.razor` (render panels after the `EntitiesSlot` and before `SectionsFragment`)
- Modify: `.../Aggregates/Views/SerginGeneratedChildDetailView.razor` + `.razor.cs` (an `Entities` block with the panels, and an `internal int Generation` that `ReloadAsync` and every succeeded command bump)
- Create: `.../Localizations/...`: a `TextDefinition` for the failed-panel line ("This part of the page could not be loaded."), in the module where SharedKernel's view texts live
- Test: `tests/.../Aggregates/DetailPanelRenderingTests.cs`, with probe panels on the existing `PlainProbe` and `ChildProbe` hosts

**Interfaces:**
- Consumes: `AggregateViewRegistry.PanelsFor`, `AggregateViewModel.PanelKey`, `ChildViewModel.PanelKey` (Task 1).
- Produces:
  - `public sealed record SerginDetailPanelContext(Guid RecordId, Guid? ParentId, int Generation);`
  - Each panel component takes `[Parameter, EditorRequired] public SerginDetailPanelContext Context { get; set; }`.
  - `SerginDetailPanels` parameters: `string? Key`, `SerginDetailPanelContext Context`. It renders each panel through `DynamicComponent` inside an `ErrorBoundary` whose `ErrorContent` is a `MudAlert` (`Severity.Error`, `Variant.Text`, `Dense`) with the failed-panel text. Each panel is keyed by `$"{panel.Component.FullName}:{Context.RecordId}"`.

- [x] **Step 1: Write the failing tests** (HTTP GET of the probe pages, the same style as `GeneratedViewProbeTests`):
  - `Root_detail_renders_panel_with_record_id`: the probe panel prints `panel:{Context.RecordId}`. Assert that the HTML contains `panel:{id}`.
  - `Child_detail_renders_panel_with_parent_id`: the probe child panel prints `child:{RecordId}:{ParentId}`.
  - `View_without_key_renders_no_panel`.
  - `Failing_panel_shows_error_line_and_keeps_fields`: the probe panel throws in `OnParametersSet`. Assert that the HTML contains the failed-panel text and the record's field value.
  - `Child_reload_bumps_generation`: the same pattern as the root generation test that uses `HeaderReloadAsync`, on the child view's `Generation`.
- [x] **Step 2: Run** `--filter "FullyQualifiedName~DetailPanelRenderingTests"`. Expected: FAIL.
- [x] **Step 3: Implement.** The root view passes `new SerginDetailPanelContext(Id, null, Generation)`. The child view passes `new SerginDetailPanelContext(Id, RootId, Generation)`. Render panels only once `record is not null`.
- [x] **Step 4: Run** the filter, plus `GeneratedViewProbeTests` and `GeneratedDeviceModelViewTests`. Expected: PASS.
- [x] **Step 5: Document** detail panels in `docs/architecture/blazor-ui.md`: one short section with the key, the configuration, the context, the guard and the ErrorBoundary.
- [x] **Step 6: Commit** the SharedKernel part in the submodule, then the tests, docs and pointer in the worktree.

### Task 3: DeviceManagement: declare the panel keys

**Files:**
- Create: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Application.Contracts/DeviceManagementPanelKeys.cs`
- Modify: `.../DeviceManagement.Presentation.Blazor/Devices/DeviceViewConfiguration.cs`, `.../Manufacturers/ManufacturerViewConfiguration.cs`
- Test: `tests/.../Aggregates/GeneratedDeviceViewTests.cs` (one more fact)

**Interfaces:**
- Produces: `public static class DeviceManagementPanelKeys { public const string Device = "dm.device"; public const string DeviceModel = "dm.device-model"; }`

- [x] **Step 1: Write the failing test** `Device_and_model_views_declare_panel_keys`: from the host's `AggregateViewRegistry`, `For<Device>().PanelKey == "dm.device"`, and the `Manufacturer` model's `DeviceModel` child has `PanelKey == "dm.device-model"`.
- [x] **Step 2: Run** it. Expected: FAIL.
- [x] **Step 3: Implement** with `view.PanelKey(DeviceManagementPanelKeys.Device)` and `child.PanelKey(DeviceManagementPanelKeys.DeviceModel)`.
- [x] **Step 4: Run** it. Expected: PASS.
- [x] **Step 5: Commit.**

### Task 4: Connector: device profile scope check

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application/DeviceProfiles/DeviceProfileScopeCheck.cs`
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Contracts/DeviceProfiles/DeviceProfileErrorCodes.cs` (if no such class exists; otherwise add the code there)
- Modify: `.../Application/DeviceProfiles/Commands/Cosem/CosemRequestCheck.cs` (use the shared check, behaviour unchanged)
- Modify: the validators `UpdateDeviceProfileCommandValidator`, `SetDeviceKeysCommandValidator`, `ClearDeviceKeyCommandValidator`, `ClearDeviceConnectionProfileCommandValidator`
- Modify: `.../Application.Configurations/DeviceProfiles/DeviceProfileTexts.cs` (new pair `ProfileNotPermittedOnScope`: "Not allowed in this scope" / "You do not hold this right in the device's scope.")
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector/DeviceProfiles/DeviceProfileInstallationExtensions.cs` (register the check, scoped)
- Test: `tests/.../Connector/DeviceProfileScopeTests.cs`

**Interfaces:**
- Produces:
  - `DeviceProfileErrorCodes.NotPermittedOnScope = "DeviceProfiles.NotPermittedOnScope"`.
  - `internal sealed class DeviceProfileScopeCheck(IDeviceProfileRepository profiles, IScopeAuthorization authorization, IRunItemContext runItem, ISender sender)` with:
    - `Task<bool> IsInReachAsync(DeviceProfileId id, CancellationToken ct)` (the logic of `CosemRequestCheck.IsInReachAsync` moved here, with its `DeviceManagementUnavailable` flag as a public read-only property)
    - `Task<bool> HoldsOnCurrentScopeAsync(PermissionDefinition permission, CancellationToken ct)`
    - `void Apply<T>(AbstractValidator<T> validator, PermissionDefinition permission) where T : IEntityTarget<DeviceProfile, DeviceProfileId>`, which adds reach (`MustExistIn`) and then the scope right (`OverridePropertyName(DeviceProfileErrorCodes.NotPermittedOnScope)`), with cascade stop.
  - `CosemRequestCheck` takes `DeviceProfileScopeCheck` in place of its own reach code. It still reports `CosemErrorCodes.NotPermittedOnScope` with the COSEM text.

- [x] **Step 1: Write the failing tests**, using the `RbacScenario` pattern from `CosemCommandValidationTests.Cosem_right_held_only_on_another_scope_is_refused`:
  - `Update_set_keys_clear_key_clear_connection_profile_refused_with_right_only_on_another_scope`: the caller has Read on North, and `devices.update` plus `devices.keys` only on South. Each of the four commands on a North device is refused with an error code `DeviceProfiles.NotPermittedOnScope`.
  - `Same_commands_pass_with_right_on_device_scope`: no error carries that code, and each command succeeds.
  - `Profile_of_device_out_of_reach_is_not_found`: a device in South, a caller reaching only North. Update returns `ErrorType.NotFound`.
- [x] **Step 2: Run** `--filter "FullyQualifiedName~DeviceProfileScopeTests"`. Expected: FAIL (the commands pass).
- [x] **Step 3: Implement.** Each of the four validators calls `check.Apply(this, <its permission>)` first. The permissions are `DeviceProfilePermissions.Update` for Update and Clear connection profile, and `DeviceProfilePermissions.Keys` for Set keys and Clear key.
- [x] **Step 4: Run** the filter, plus `CosemCommandValidationTests`, `DeviceProfileCommandTests` and `SetKeysDialogTests`. Expected: PASS. Existing tests run as the default caller, who must still reach the devices; fix any test seed that now fails because it never put the device in a scope.
- [x] **Step 5: Commit.**

### Task 5: Connector: lookups by DM id

**Files:**
- Create: `.../Application.Contracts/DeviceProfiles/Commands/GetByDevice/GetDeviceProfileByDeviceIdQueryCommand.cs`
- Create: `.../Application/DeviceProfiles/Commands/GetByDevice/GetDeviceProfileByDeviceIdQueryCommandHandler.cs`
- Create: `.../Application.Contracts/DeviceModelProfiles/Commands/GetByModel/GetDeviceModelProfileByModelIdQueryCommand.cs`, `DeviceModelConnectionResponse.cs`
- Create: `.../Application/DeviceModelProfiles/Commands/GetByModel/GetDeviceModelProfileByModelIdQueryCommandHandler.cs`
- Modify: `IGetDeviceProfileQueryRepository` + its Infrastructure implementation (add the by-device read), and the model profile query repository + implementation (add the by-model read and the inheriting count)
- Modify: `.../Application/DeviceProfiles/Commands/GetAudit/GetDeviceProfileAuditQueryCommandHandler.cs` (reach + scope)
- Modify: the request configurations in `.../Application.Configurations/DeviceProfiles/Commands` and `.../DeviceModelProfiles/Commands` (permissions `DeviceProfilePermissions.Read`, `DeviceModelProfilePermissions.Read`)
- Test: `tests/.../Connector/ConnectorLookupTests.cs`

**Interfaces:**
- Consumes: `DeviceProfileScopeCheck` (Task 4).
- Produces:
  - `public sealed record GetDeviceProfileByDeviceIdQueryCommand(Guid DmDeviceId) : IQuery<DeviceProfileQueryResponse>`. The handler is versioned like `GetDeviceProfileByIdQueryCommandHandler`. It runs in this order:
    1. Reach, through `CosemDeviceReach.CheckAsync`. Out of reach returns `NotFound`.
    2. The read right on the current scope. Missing returns `Error.Forbidden(DeviceProfileErrorCodes.NotPermittedOnScope)`.
    3. The profile by device. None returns `Error.NotFound("DeviceProfiles.NotOpened")`.
  - `public sealed record GetDeviceModelProfileByModelIdQueryCommand(Guid DmDeviceModelId) : IQuery<DeviceModelConnectionResponse>`.
  - `public sealed record DeviceModelConnectionResponse(DeviceModelProfileQueryResponse Profile, int InheritingDeviceCount);`. It is versioned, with the version of the model profile. `InheritingDeviceCount` counts live device profiles on the model that lack an own key of at least one kind. No profile returns `NotFound("DeviceModelProfiles.NotOpened")`.
  - Use the codes `DeviceProfiles.NotOpened` and `DeviceModelProfiles.NotOpened` as constants next to `NotPermittedOnScope`.

- [x] **Step 1: Write the failing tests:**
  - `By_device_returns_profile_with_version`: same values as the GetOne by profile id.
  - `By_device_without_profile_is_not_opened`: the error code is `DeviceProfiles.NotOpened`.
  - `By_device_read_right_only_on_other_scope_is_forbidden`: the code is `DeviceProfiles.NotPermittedOnScope`.
  - `Audit_read_right_only_on_other_scope_is_forbidden`.
  - `By_model_counts_inheriting_devices`: three profiles on the model. One has no own keys, one has an own encryption key only, one has all three own keys. Expect `InheritingDeviceCount == 2`, and `Profile.DeviceCount == 3`.
  - `By_model_without_profile_is_not_opened`.
- [x] **Step 2: Run** `--filter "FullyQualifiedName~ConnectorLookupTests"`. Expected: FAIL.
- [x] **Step 3: Implement.** The raw SQL adds `deleted_at_utc IS NULL` and never selects key columns. It selects only `encryption_key IS NOT NULL`-style booleans.
- [x] **Step 4: Run** the filter. Expected: PASS.
- [x] **Step 5: Commit.**

### Task 6: Connector: device Connection panel

**Files:**
- Create: `.../Connector.Presentation.Blazor/ConnectorPanels.cs` (the `IDetailPanelConfiguration`)
- Create: `.../Presentation.Blazor/DeviceProfiles/Components/DeviceConnectionPanel.razor` + `.razor.cs`
- Create: `.../Presentation.Blazor/DeviceProfiles/Components/EditDeviceConnectionDialog.razor` + `.razor.cs`
- Create: `.../Presentation.Blazor/DeviceProfiles/Components/ProfileAuditDialog.razor` + `.razor.cs` (if the generated audit view cannot be hosted in a dialog as is)
- Modify: `.../Presentation.Blazor/DeviceProfiles/DeviceProfileUiTexts.cs`. New texts:
  - `ConnectionTitle` "Connection"
  - `FromConnector` "From Connector"
  - `NotOpened` "Connector profile not opened yet. It opens when the Connector receives the new device."
  - `NotPermittedHere` "You may not see Connector settings in this scope."
  - `EditConnection` "Edit connection"
  - `History` "History"
  - `Setting`, `EffectiveValue`, `ComesFrom` (column headers)
  - `LastPushCounter` "Last push counter"
- Test: `tests/.../Connector/DeviceConnectionPanelTests.cs`

**Interfaces:**
- Consumes: `SerginDetailPanelContext` (Task 2), `DeviceManagementPanelKeys.Device` (Task 3), `GetDeviceProfileByDeviceIdQueryCommand` (Task 5), the existing `SetKeysDialog`, `ClearDeviceKeyCommand`, `ClearDeviceConnectionProfileCommand`, `UpdateDeviceProfileCommand` and `DeviceProfileStatusValue`.
- Produces: `ConnectorPanels.Configure` adds `DeviceConnectionPanel` to `DeviceManagementPanelKeys.Device` at order 100. Task 7 adds the model panel line.

What the panel renders (`MudPaper`):
- **Header:** the title, the "From Connector" caption and the status chip. While Pending, an alert below names the pending reason.
- **Table** (columns: setting, effective value, comes from), rows in this order:
  - standard (from the model)
  - logical name
  - system title (Derived under FID2)
  - connection profile, linked to `/cn/connection-profiles/{id}`
  - the three keys (set / not set)
  - last push counter
  - last read
- **Actions**, each shown only when `IScopeAuthorization` grants its permission on the current scope:
  - Edit connection (`devices.update`)
  - Set keys (`devices.keys`)
  - Clear for each own key (`devices.keys`)
  - Clear connection profile while it is Own (`devices.update`)
  - History (`devices.read`)
- **States:**
  - `DeviceProfiles.NotOpened`: the not-opened text and a Reload button.
  - `DeviceProfiles.NotPermittedOnScope` or Forbidden: the not-permitted text.
  - The user lacks `permission.cn.devices.read` everywhere: nothing.
- **After an action succeeds:** reload, and show the same snackbars as the old keys slot.

- [x] **Step 1: Write the failing tests** (HTTP GET `/dm/devices/{id}` as in `GeneratedDeviceViewTests`, using `RbacScenario` callers where scope matters):
  - `Device_page_shows_connection_panel_with_effective_values`: contains "Connection", the logical name, and "From model" for an inherited key.
  - `Pending_profile_shows_reason`.
  - `Device_without_profile_shows_not_opened`.
  - `Caller_without_cn_read_sees_no_panel`: the DM page renders and the HTML lacks "From Connector".
  - `Caller_with_cn_read_only_on_other_scope_sees_not_permitted` (Review Focus 1).
  - `Actions_hidden_without_their_permission`: with read only, there is no "Edit connection" and no "Set keys".
  - `No_key_hex_in_markup` (Review Focus 5): give the device and the model known keys, then GET the page and assert that neither key's hex appears, in either upper or lower case.
  - `Set_keys_from_panel_passes_loaded_version` (Review Focus 2): load the panel's version, simulate a push (bump `row_version` as `SetKeysDialogTests` does), then send Set keys with the old version. Expect 412 handling: the dialog reloads and a second send succeeds. Reuse the `SetKeysDialogTests` helpers.
- [x] **Step 2: Run** `--filter "FullyQualifiedName~DeviceConnectionPanelTests"`. Expected: FAIL.
- [x] **Step 3: Implement** the panel, the dialogs and `ConnectorPanels`. Edit connection may host the generated update form in a dialog or draw its own fields (builder's choice). Either way it sends `UpdateDeviceProfileCommand` with the loaded version.
- [x] **Step 4: Run** the filter, plus `GeneratedDeviceViewTests`. Expected: PASS.
- [x] **Step 5: Commit.**

### Task 7: Connector: model Connection panel

**Files:**
- Create: `.../Presentation.Blazor/DeviceModelProfiles/Components/DeviceModelConnectionPanel.razor` + `.razor.cs`
- Create: `.../DeviceModelProfiles/Components/EditModelConnectionDialog.razor` + `.razor.cs`
- Modify: `ConnectorPanels.cs` (add the model panel to `DeviceManagementPanelKeys.DeviceModel` at order 100), and `DeviceModelProfileUiTexts.cs`. New texts:
  - `ConnectionTitle`, `FromConnector`, `EditConnection`, `SetDefaultKeys`
  - `NotOpened` "Connector profile not opened yet. Until it opens, the model's devices follow the Generic standard with no default keys."
  - `Inherit` "{Inheriting} of {Devices} devices inherit these keys. Changing a key resets their push counters."
- Test: `tests/.../Connector/DeviceModelConnectionPanelTests.cs`

**Interfaces:**
- Consumes: `GetDeviceModelProfileByModelIdQueryCommand` and `DeviceModelConnectionResponse` (Task 5), `SetDefaultKeysDialog`, `UpdateDeviceModelProfileCommand`, the model's ClearKey command.
- Produces: nothing new for later tasks.

Body: standard, connection profile (or "the default"), and the three default keys (set / not set). Below them the inherit line, and these actions:
- Edit connection (`device-model-profiles.update`)
- Set default keys and Clear (`device-model-profiles.keys`)
- History (`device-model-profiles.read`)

Permissions are checked on any scope, because the model catalog is global.

- [x] **Step 1: Write the failing tests** (GET `/dm/manufacturers/{m}/models/{id}`):
  - `Model_page_shows_connection_panel`: contains the standard, and "2 of 3 devices inherit" for the Task 5 seed shape.
  - `Model_without_profile_shows_not_opened`.
  - `Caller_without_model_profile_read_sees_no_panel`.
  - `No_default_key_hex_in_markup`.
- [x] **Step 2: Run** `--filter "FullyQualifiedName~DeviceModelConnectionPanelTests"`. Expected: FAIL.
- [x] **Step 3: Implement.**
- [x] **Step 4: Run** the filter, plus `GeneratedDeviceModelViewTests`. Expected: PASS.
- [x] **Step 5: Commit.**

### Task 8: Connector: redirects, cleanup, docs

**Files:**
- Modify: `.../DeviceProfiles/Pages/DeviceProfileDetailPage.razor` (+ new `.razor.cs`) to redirect. Delete `DeviceProfileEditPage.razor` and add `/cn/device-profiles/{Id:guid}/edit` as a second `@page` on the redirect page.
- Modify: `.../DeviceModelProfiles/Pages/DeviceModelProfileDetailPage.razor` (+ `.razor.cs`) the same way. Delete `DeviceModelProfileEditPage.razor`.
- Modify: `DeviceProfileViewConfiguration.cs` and `DeviceModelProfileViewConfiguration.cs`: remove the `DetailEntities` keys slots, keep the routes (the list rows use them). If `AggregateViewGuard` requires the edit route to be a generated form page, keep the edit route declared and say so in a code comment.
- Delete: `DeviceProfileKeysSlot.*` and `DeviceModelProfileKeysSlot.*`, if nothing else references them.
- Modify: `src/Modules/Connector/CLAUDE.md` (panels, scope check, redirects) and `src/Modules/DeviceManagement/CLAUDE.md` (panel keys under Pages).
- Test: `tests/.../Connector/ConnectorRedirectTests.cs`; update `DeviceProfilePageTests` and `DeviceModelProfilePageTests` where they assert the old detail or edit content.

**Interfaces:**
- Consumes: `GetDeviceProfileByIdQueryCommand`, `GetDeviceModelProfileByIdQueryCommand` (existing; the model response carries the manufacturer id from `cn.device_model`, null while the copy has no row).

Redirect rules (`NavigationManager.NavigateTo(target, replace: true)`):
- Device profile goes to `/dm/devices/{DeviceId}`.
- Model profile goes to `/dm/manufacturers/{ManufacturerId}/models/{DeviceModelId}`.
- A model profile with a null manufacturer id goes to `/cn/device-model-profiles`, with a snackbar text `DeviceModelProfileUiTexts.ModelUnknown`: "The Connector does not know this model's manufacturer yet. Run Sync to fix it."
- Not found renders the usual problem panel (`SerginProblem` or what the generated view uses) and does not redirect.

- [x] **Step 1: Write the failing tests** (`HttpClient` with `AllowAutoRedirect = false`):
  - `Device_profile_detail_redirects_to_dm_device`: 302, with `Location` `/dm/devices/{dmId}`.
  - `Device_profile_edit_redirects_to_dm_device`.
  - `Model_profile_detail_redirects_to_dm_model`.
  - `Model_profile_without_copy_row_redirects_to_list`.
  - `Retired_profile_detail_is_not_found` (Review Focus 4): 200 with "Not found" and no `Location`.
  - `List_row_links_still_target_cn_detail_route`: the list HTML contains `href="/cn/device-profiles/{id}"`.
- [x] **Step 2: Run** `--filter "FullyQualifiedName~ConnectorRedirectTests"`. Expected: FAIL.
- [x] **Step 3: Implement** the redirects and the deletions. Update the two CLAUDE.md files.
- [x] **Step 4: Run** the whole integration suite once (`dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/...`) and `dotnet build Sergin.MeterMinder.slnx`. Expected: build with 0 warnings and every test PASS.
- [x] **Step 5: Commit.**
