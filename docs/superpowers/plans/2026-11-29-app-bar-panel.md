# One App Bar Panel Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the app bar's Activity button and notification bell with one shell-owned panel. The panel shows running runs above module-added sections, and the Notifications module adds the inbox as the first section.

**Architecture:** SharedKernel gets a UI-free contract (`SerginAppBarPanelSection` on `ISerginWebUiModule`) and the catalog collects it. `SerginActivityIndicator` is renamed and grown into `SerginAppBarPanel`, keeping all its activity logic. It renders every section's watcher always, and the body and actions only while open. Each section reaches the panel through a cascaded per-section context. Notifications splits `NotificationBell` into a watcher and actions component and reuses `NotificationInbox` as the body.

**Tech Stack:** .NET 10, Blazor Server, MudBlazor 9.9.0, xUnit + `HtmlRenderer` in-process renders, Testcontainers Postgres.

**Spec:** `docs/superpowers/specs/2026-11-29-app-bar-panel-design.md`

## Global Constraints

- `TreatWarningsAsErrors`, `AnalysisMode=All` and SonarAnalyzer gate every line. `.razor` files are markup-only, with no `@code`.
- `Sergin.SharedKernel.Modules` stays free of any UI library: component types travel as `Type` and icons as `string`.
- Every visible text is a declared `TextDefinition`. Reuse existing keys. This plan adds **no** new text key, so `catalog-keys.txt` and `dev-seed.sql` do not change. If a task finds it needs one, add the key, its `fa` row and the pin in that task.
- These keys are kept as they are: `NotificationsUiTexts.BellTitle`, `BellLabel` and `MarkAllRead`, and `TaskUiTexts.Activity.*`.
- Three repos are involved. SharedKernel (`src/SharedKernel`) and Notifications (`src/Modules/Administration/Notifications`) are submodules; the tests live in the root repo. Commit in each repo on a branch named `app-bar-panel`. Never add a `Co-Authored-By` trailer.
- The `ActivityPanelState` API is unchanged (`Rows`, `RowsChanged`, `IsRunning`, `OpenAsync`, `NotifyStarted`).

## Review Focus

1. **A watcher reports before the activity read has loaded, or the activity read fails.** The button must still render, driven by the watcher alone. Test in Task 2: `ASectionReport_ShowsTheButton_EvenWhenTheActivityReadFails`.
2. **The panel is open when the only section hides and nothing runs.** The modal must not be empty: it shows the Running block with "Nothing running". Test in Task 2: `AllSectionsHidden_AndNothingRunning_ShowsNothingRunning`.
3. **An anonymous viewer gets nothing, even if a watcher reports.** Test in Task 2: `AnAnonymousViewer_GetsNoButton_EvenWhenASectionReports`.
4. **Two sections with the same `Order` are sorted by module order, not refused.** Test in Task 1: `Catalog_SortsSectionsByOrder_ThenModuleOrder`.
5. **A link followed inside the inbox closes the panel, and "Show" on a started snackbar opens it.** Tests: Task 3 `Inbox_OpeningANotification_ClosesThePanel` and Task 2 `PanelStateOpen_OpensThePanel`.

---

### Task 0: Workspace

- [ ] **Step 1:** Create the root worktree on branch `app-bar-panel` (CLAUDE.md worktree rule), then run `git submodule update --init --recursive` inside it.
- [ ] **Step 2:** In `src/SharedKernel` and in `src/Modules/Administration/Notifications`, run `git checkout -b app-bar-panel` from each submodule's `main`.
- [ ] **Step 3:** Run `dotnet build Sergin.MeterMinder.slnx`. Expected: `Build succeeded`, 0 warnings.

### Task 1: The contract and the catalog (SharedKernel)

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Modules/SerginAppBarPanelSection.cs`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Modules/ISerginWebUiModule.cs` (new member, and the `AppBarComponents` doc comment now says "after the app bar panel")
- Modify: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Modules/SerginUiModuleCatalog.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Shell/ShellSlotRenderingTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace Sergin.SharedKernel.Modules;
  public sealed record SerginAppBarPanelSection(
      TextDefinition Heading, string Icon, int Order, Type Watcher, Type Body,
      Type? Actions = null, bool RecordsFinishedRuns = false);

  // ISerginWebUiModule
  IReadOnlyCollection<SerginAppBarPanelSection> AppBarPanelSections => [];

  // SerginUiModuleCatalog
  public IReadOnlyList<SerginAppBarPanelSection> AppBarPanelSections { get; }   // stable sort by Order, ties keep module order
  public bool RecordsFinishedRuns { get; }                                       // any section's flag
  internal SerginUiModuleCatalog WithAppBarPanelSections(IReadOnlyList<SerginAppBarPanelSection> sections); // test seam: same catalog, these sections
  ```

- [ ] **Step 1: Write the failing tests** in `ShellSlotRenderingTests`. Extend the existing `SlotModule` test double with an optional `IReadOnlyCollection<SerginAppBarPanelSection>` constructor argument, and add `ProbeWatcher`, `ProbeBody` and `ProbeActions` (empty `ComponentBase`s):
  - `Catalog_SortsSectionsByOrder_ThenModuleOrder`: module A has orders `[200, 100]`, module B has `[100]`. Assert that `catalog.AppBarPanelSections.Select(s => (s.Order, module))` equals `[(100,A),(100,B),(200,A)]`.
  - `Catalog_RecordsFinishedRuns_IsTrueWhenAnySectionSetsIt`: assert false with no flag set and true with one.
  - `[Theory] Catalog_RefusesABadPanelSectionType(string member)`, for the values `"Watcher"`, `"Body"` and `"Actions"`, using `typeof(string)` in that slot. Assert an `InvalidOperationException` whose message contains `$"Module {module.Name} lists System.String in AppBarPanelSections.{member}"`.
  - `WithAppBarPanelSections_ReplacesOnlyTheSections`: assert that `NavSections` and `AppBarComponents` stay equal and that `AppBarPanelSections` becomes the given list.
- [ ] **Step 2:** Run `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter "FullyQualifiedName~ShellSlotRenderingTests"`. Expected: compile failure, because `SerginAppBarPanelSection` is not defined.
- [ ] **Step 3: Implement** the record, the interface member and the catalog members. Reuse `Checked(module, $"{nameof(ISerginWebUiModule.AppBarPanelSections)}.{nameof(SerginAppBarPanelSection.Watcher)}", [type])` for each of the three types. `Actions` is checked only when not null. `WithAppBarPanelSections` is a private copy constructor.
- [ ] **Step 4:** Run the same filter. Expected: all pass, including the existing `RealHost_SlotsHoldOnlyTheNotificationComponents`.
- [ ] **Step 5:** Commit in `src/SharedKernel`: `Shell: app bar panel section contract`. Commit the test in the root repo with the same message.

### Task 2: The panel (SharedKernel)

**Files:**
- Move: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Tasks/SerginActivityIndicator.razor{,.cs}` to `…/Layout/SerginAppBarPanel.razor{,.cs}` (`git mv`; the namespace becomes `Sergin.SharedKernel.Presentation.Blazor.Layout`; class `SerginAppBarPanel`; the logger generic follows)
- Create: `…/Layout/SerginAppBarPanelSectionContext.cs`
- Modify: `…/Layout/SerginMainLayout.razor:43-44` (render `<SerginAppBarPanel />`; update the comment)
- Modify: the `ActivityPanelState` doc comment, which names "the indicator"
- Move test: `tests/…/Shell/ActivityIndicatorRenderingTests.cs` to `tests/…/Shell/AppBarPanelRenderingTests.cs`

**Interfaces:**
- Consumes: `SerginUiModuleCatalog.AppBarPanelSections` and `RecordsFinishedRuns` (Task 1).
- Produces, as a cascading value the panel wraps around each section's three components (`IsFixed="true"`, one instance per section):
  ```csharp
  namespace Sergin.SharedKernel.Presentation.Blazor.Layout;
  public sealed class SerginAppBarPanelSectionContext
  {
      public SerginAppBarPanelSection Section { get; }
      public bool IsOpen { get; }
      public Task ReportAsync(bool attention, string? label); // shows the section again if hidden, re-renders the panel
      public Task HideAsync();                                // failed read: body not rendered, report dropped
      public Task CloseAsync();                               // closes the panel
  }
  ```
  A section component takes it as `[CascadingParameter] public SerginAppBarPanelSectionContext? Panel { get; set; }`. The panel passes no parameters through `DynamicComponent`. This supersedes the spec's `ReportAsync(section, …)` signature: the per-section context carries the section, and the spec left this to the builder.

**Rendering rules (pinned by the tests below):**
- Root element class `sergin-app-bar-panel` (it was `sergin-activity`). The button is a `MudIconButton`. Its icon is `AppBarPanelSections[0].Icon`, or `Icons.Material.Outlined.WorkHistory` with no section. The modal title uses the same icon with `Heading`, or `TaskUiTexts.Activity.Heading`.
- Watchers render **outside** the `@if (Visible)` block, so they run before and regardless of the button. `Visible => !IsAnonymous && (loaded || any section has reported and is not hidden)`.
- `aria-label`/`title` is the parts joined with `"; "`. The activity part (`TaskUiTexts.Activity.OpenLabel`) comes first, and only when there is no section or `RunningCount > 0`. Then comes each non-hidden section's reported label, in order.
- Dot (`MudBadge Dot="true"`) is shown while any non-hidden section reported `attention: true`. Running runs no longer drive the dot. The busy ring (an element with class `sergin-app-bar-panel-busy` holding an indeterminate `MudProgressCircular`) is shown while `RunningCount > 0`.
- **No section:** the body is today's indicator exactly (Running heading + "Nothing running" when empty, Finished + Clear while finished rows remain).
- **With sections:** the Running block is shown while `RunningCount > 0`. Each non-hidden section's `Body` follows in order. Finished and Clear are shown only when `!catalog.RecordsFinishedRuns`. Block headings (overline: `TaskUiTexts.Activity.Running`, and each section's `Heading`) are shown only when two or more blocks are shown. When no block would show, the Running block is shown with "Nothing running".
- Actions: each non-hidden section's `Actions`, then Clear (by the rule above), then Close.
- `ActivityPanelState.OpenRequested` opens the panel, as it does today.

- [ ] **Step 1: Move the test file and rename** `SerginActivityIndicator` to `SerginAppBarPanel` and `IndicatorHost` to `PanelHost` in it. In `InitializeAsync`, replace the `SerginUiModuleCatalog` singleton with `catalog.WithAppBarPanelSections([])`, so every existing case pins the no-section mode. Update the assertions:
  - `Marker` becomes `"sergin-app-bar-panel"`.
  - `WithOneRunningRun_TheBadgeDotShows_AndItPolls` is renamed `WithOneRunningRun_TheBusyRingShows_AndItPolls`. Assert that `sergin-app-bar-panel-busy` is present and `mud-badge-dot` is absent.
  - Every other assertion stays, the `aria-label="Activity, N running"` ones included.
- [ ] **Step 2: Add the new failing tests** over test-only sections, declared in the test file:
  - `ProbeWatcher` (it reports through `Panel` when a static `ProbeSignal` tells it to).
  - `ProbeBody` (renders `<span>probe-body</span>`).
  - `ProbeActions` (renders `<span>probe-actions</span>`).
  - Probe heading text `TextDefinition` "Probe", probe icon `"probe-icon"`.

  A helper `RenderWithSectionsAsync(IReadOnlyList<SerginAppBarPanelSection>, …)` replaces the catalog with those sections. The tests:
  - `NoSection_ShowsFinishedAndClear`: run seeded and completed. Assert the Finished heading and the Clear button are present.
  - `ASectionThatRecordsFinishedRuns_HidesFinishedAndClear`: the same run. Assert that neither is present.
  - `ASectionReport_DrivesTheDotAndTheLabel`: report `(true, "Probe, 2 waiting")`. Assert `mud-badge-dot` and `aria-label="Probe, 2 waiting"`. Then seed a running run, reload, and assert `aria-label="Activity, 1 running; Probe, 2 waiting"`.
  - `ASectionHide_RemovesItsBody_AndKeepsThePanel`: open, report, assert `probe-body`; then `HideAsync`, and assert no `probe-body` and the marker still present.
  - `HeadingsShow_OnlyWithTwoOrMoreBlocks`: open with nothing running, and assert that the "Probe" overline is absent. Seed a running run, reload, and assert that both the "Running" and "Probe" overlines are present.
  - `TheBodyAndActions_RenderOnlyWhileOpen`: before open, assert no `probe-body` and no `probe-actions`; after open, both.
  - `ASectionReport_ShowsTheButton_EvenWhenTheActivityReadFails` (Review Focus 1): use the `IndicatorFaults` read failure.
  - `AllSectionsHidden_AndNothingRunning_ShowsNothingRunning` (Review Focus 2).
  - `AnAnonymousViewer_GetsNoButton_EvenWhenASectionReports` (Review Focus 3).
  - `TheButtonIcon_IsTheFirstSections`: assert that `"probe-icon"` appears in the rendered `MudIconButton`.
  - `PanelStateOpen_OpensThePanel` (Review Focus 5): `ActivityPanelState.OpenAsync()`, then assert the dialog content is rendered.
- [ ] **Step 3:** Run `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter "FullyQualifiedName~AppBarPanelRenderingTests"`. Expected: compile failure, because `SerginAppBarPanel` is not defined.
- [ ] **Step 4: Implement** the move, the context and the rendering rules above, and swap the layout tag. Keep every member the existing tests use (`StartAsync`, `IsSubscribed`, `IsPolling`, `IsIdle`, `CancelAsync`, `ClearAsync`, `ToggleAsync`). The CSS for the ring sits around the icon button without changing its hit area, and uses logical properties (`inset-inline-*`) so RTL looks right.
- [ ] **Step 5:** Run the Step 3 filter, then `--filter "FullyQualifiedName~Shell|FullyQualifiedName~Tasks"`. Expected: all pass.
- [ ] **Step 6:** Commit in `src/SharedKernel`: `Shell: one app bar panel for activity and module sections`. Commit the tests in the root repo.

### Task 3: The inbox as a panel section (Notifications)

**Files:**
- Create: `src/Modules/Administration/Notifications/Sergin.Administration.Notifications.Presentation.Blazor/NotificationsAppBar.cs` (`public static class`, `Sections` property, next to `NotificationsNavigation`)
- Create: `…/Notifications/Components/NotificationPanelWatcher.cs` (a code-only component deriving from `NotificationLiveComponent`, with no `.razor`)
- Create: `…/Notifications/Components/NotificationPanelActions.razor{,.cs}` (derives from `NotificationLiveComponent`)
- Modify: `…/Notifications/Components/NotificationInbox.razor.cs` (after `OnOpened`, also `await (Panel?.CloseAsync() ?? Task.CompletedTask)`; `OnOpened` is kept)
- Modify: `src/Modules/Administration/Notifications/Sergin.Administration.Notifications/NotificationsModule.cs:47` (`AppBarComponents` becomes `[]`; `AppBarPanelSections => NotificationsAppBar.Sections`)
- Delete: `…/Notifications/Components/NotificationBell.razor{,.cs}`
- Modify the doc comments that name the bell: `NotificationLiveComponent`, `NotificationSummarySource`, `NotificationsNavigation`
- Modify test: `tests/…/Notifications/NotificationUiHarness.cs` (`RenderAsync<TComponent>` wraps the component in a `CascadingValue` of a `SerginAppBarPanelSectionContext` built from `NotificationsAppBar.Sections[0]`; `RenderBellAndBannerAsync` becomes `RenderWatcherAndBannerAsync`)
- Move test: `tests/…/Shell/NotificationBellRenderingTests.cs` to `tests/…/Shell/NotificationPanelSectionTests.cs`
- Modify test: `tests/…/Shell/ShellSlotRenderingTests.cs` (`RealHost_…`)

**Interfaces:**
- Consumes: `SerginAppBarPanelSection` and `SerginAppBarPanelSectionContext` (Tasks 1 and 2).
- Produces:
  ```csharp
  NotificationsAppBar.Sections == [new(NotificationsUiTexts.BellTitle, Icons.Material.Filled.Notifications, Order: 100,
      Watcher: typeof(NotificationPanelWatcher), Body: typeof(NotificationInbox),
      Actions: typeof(NotificationPanelActions), RecordsFinishedRuns: true)]
  ```
  - `NotificationPanelWatcher`: its `LoadOnceAsync` reads `NotificationSummarySource.GetAsync()` and calls `Panel.ReportAsync(unread > 0, Localizer.Text(NotificationsUiTexts.BellLabel, new { Count }))`. `Hide()` calls `Panel.HideAsync()`. `OnStarting()` calls `Summary.Listen()`, as the bell did. It exposes `internal int Unread`.
  - `NotificationPanelActions` holds the Mark all read button: `Disabled="@(Unread == 0)"`, and `internal Task MarkAllReadAsync()` sends `MarkAllNotificationsReadCommand`.

- [ ] **Step 1: Write the failing tests.** Move the bell tests to `NotificationPanelSectionTests`, rendering `NotificationPanelWatcher`. Its harness context records the last report as `(bool Attention, string? Label)` and whether `HideAsync` was called. The cases:
  - `Watcher_NotPrerendered`: assert that `/dm/devices` has no `sergin-app-bar-panel` marker.
  - `Watcher_ReportsUnread`: two raised. Assert the report is `(true, "Notifications, 2 unread")`, with `IsSubscribed` and `IsPolling`.
  - `Watcher_NoNotifications_ReportsNoAttention`: assert the report is `(false, "Notifications, 0 unread")`.
  - `Watcher_SignalReloads` and `Watcher_BroadcastReloads_AnotherUsersSignalDoesNot`: the existing bodies, asserting on the report label.
  - `Actions_MarkAllRead_ClearsTheReport`: render the watcher and the actions in one scope, call `MarkAllReadAsync`, and wait until the report is `(false, "Notifications, 0 unread")`.
  - `Watcher_FailedSummary_HidesTheSectionOnly`: assert `HideAsync` was called and the harness did not throw.
  - `Watcher_Dispose_Unsubscribes_AndStopsPolling`: the existing body.
  - `Inbox_OpeningANotification_ClosesThePanel` (Review Focus 5): render `NotificationInbox` in the harness context, open one row, and assert the context's `CloseAsync` was called.

  Update the banner tests that used `RenderBellAndBannerAsync`. In `ShellSlotRenderingTests.RealHost_…`, assert that `catalog.AppBarComponents` is empty and `catalog.AppBarPanelSections` is the single `NotificationPanelWatcher` section with `RecordsFinishedRuns`.
- [ ] **Step 2:** Run `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter "FullyQualifiedName~NotificationPanelSectionTests|FullyQualifiedName~ShellSlotRenderingTests|FullyQualifiedName~NotificationBanner"`. Expected: compile failure, because `NotificationPanelWatcher` is not defined.
- [ ] **Step 3: Implement** the files above and delete the bell.
- [ ] **Step 4:** Run the Step 2 filter, then `--filter "FullyQualifiedName~Notifications|FullyQualifiedName~Shell|FullyQualifiedName~PseudoLocaleSweepTests"`. Expected: all pass.
- [ ] **Step 5:** Commit in `src/Modules/Administration/Notifications`: `Inbox moves into the app bar panel`. Commit the tests in the root repo.

### Task 4: Docs, full run, PRs

**Files:**
- Modify: `src/SharedKernel/.claude/CLAUDE.md` ("Tasks": the activity indicator is now the panel's Running block; the panel and section contract under the Blazor shell notes)
- Modify: `src/Modules/Administration/Notifications/.claude/CLAUDE.md` (the bell is now a panel section: watcher, inbox, actions)
- Modify: `.claude/CLAUDE.md`:
  - the Notifications bullet ("app bar bell" becomes "the app bar panel's inbox section");
  - the `Notifications/` test list (`NotificationInboxTests` wording);
  - `Shell/ActivityIndicatorRenderingTests` becomes `Shell/AppBarPanelRenderingTests`;
  - `Shell/NotificationBellRenderingTests` becomes `Shell/NotificationPanelSectionTests`.

- [ ] **Step 1:** Edit the three docs as listed. Then run `grep -rn "NotificationBell\|SerginActivityIndicator\|ActivityIndicatorRenderingTests" --include=*.md --include=*.cs --include=*.razor src tests .claude | grep -v /obj/ | grep -v /bin/`. Expected: no output, except the dated specs and plans under `docs/`, which are left as written.
- [ ] **Step 2:** Start Docker Desktop if `docker info` fails (memory: daemon usually down), then run `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj`. Expected: 0 failed. The three TickerQ end-to-end tests are skipped, as before.
- [ ] **Step 3:** Headless check (memory: Playwright on :5555). Start the host and confirm three things:
  - one icon in the app bar, with no Activity text button;
  - starting Read profile on a device shows the busy ring, and "Show" opens the panel with the run on top;
  - once it finishes, the run appears only in the inbox section, with no Finished section.

  Screenshot to the scratchpad.
- [ ] **Step 4:** Commit the docs in each repo. Push the `app-bar-panel` branches and open the PRs in this order:
  1. SharedKernel;
  2. Notifications, which needs the SharedKernel PR;
  3. root, which bumps both submodule pointers and holds the tests and `CLAUDE.md`.

  Each PR body names the other two.
