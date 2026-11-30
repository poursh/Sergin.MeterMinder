# One app bar panel for activity and notifications — design

Date: 2026-11-29. Status: draft for approval.

## Intent

The app bar carries two buttons that do overlapping jobs: SharedKernel's **Activity** button
(`SerginActivityIndicator`, the user's background runs) and the Notifications module's **bell**
(`NotificationBell`, the inbox). Two problems follow:

1. **The app bar is crowded.** Activity is a text button ("Activity") beside an icon-only bell, next to the scope
   picker, the language switcher, the user name, sign-out and the theme toggle.
2. **Every finished run shows twice.** Since the notification center (2026-11-25), every manual, Run now and Run once
   run raises a `sys.task.*` notification for each outcome, and a cron run for its failures. The same runs also stay
   in Activity's "Finished (last 24 h)" section. The user sees one result in two places with two different "done"
   gestures: Clear for Activity, mark read for the inbox.

This design replaces both buttons with **one app bar panel**. SharedKernel owns it. Its running runs are shown at
the top, and a module can add its own section below them. The Notifications module adds the inbox. A finished run
then shows in one place only: the inbox.

Success: the app bar has one icon where it had two buttons. A user opens it and sees what is running now, with
progress and Cancel, above their notifications. A finished run appears once, as an inbox row.

## Goals

- One app bar button and one modal panel, owned by SharedKernel's shell.
- A small, general contract that lets a module add a section to that panel: its body, its dialog actions, and its
  contribution to the button's badge. The Notifications module is the first and only user today.
- The panel's built-in **Running** block: today's running rows with their progress, Cancel and "Can't be cancelled",
  shown only while at least one run is unfinished.
- When a section declares that it records finished runs (the inbox does), the panel drops Activity's "Finished"
  section and its Clear button.
- A host without such a section, for example one without the Notifications module, keeps today's Running and
  Finished sections and Clear. Nothing is lost.
- The button shows both signals without one hiding the other: a dot for anything a section reports (unread), and a
  busy ring while a run is unfinished.

## Non-goals

- Changing which runs raise notifications. The task alert table from the notification center design stays as it is.
- Changing the banner (`NotificationBanner`). It stays a page banner component.
- Changing `ISerginWebUiModule.AppBarComponents`. It stays for any other app bar component a module adds. The
  Notifications module stops using it for the bell.
- Tabs, filters or search inside the panel.
- A drawer entry or a page for the panel.

## Anti-goals

- A finished run that shows in both the Running block and the inbox: that is the duplicate this design removes.
- A host without the Notifications module that silently loses finished-run feedback.
- SharedKernel referencing the Notifications module, or knowing its types.
- A panel that breaks the shell. A failed load in one section hides that section, never the panel or the app bar,
  as each component does today.
- A regression in what pages read from `ActivityPanelState`: `IsRunning(...)` for a page's own record, and
  `OpenAsync()` behind the "Show" action of the started snackbar.

## Constraints

- SharedKernel cannot reference any module. The contract lives in `Sergin.SharedKernel.Modules`, which must stay
  free of any UI library. Component types travel as `Type`, as `AppBarComponents` does, and icons as `string`, as
  `SerginNavItem.Icon` does.
- The inbox loads only while it is shown, because `NotificationInbox` loads itself when rendered. The unread count
  must stay live while the panel is closed, as the bell's does today (`NotificationLiveComponent`: signal, a poll, a
  failed read hides).
- The activity read must keep running while the panel is closed. `ActivityPanelState.Rows` feeds pages, and the
  finished-run snackbar comes from it.
- SharedKernel and Notifications are submodules, so the change lands as one PR in each repo plus a pointer bump here.
  SharedKernel goes first: the Notifications PR needs the new contract.
- The build rules apply (`TreatWarningsAsErrors`, no `@code` blocks, every visible text a declared `TextDefinition`).
  The pseudo-locale sweep must stay green.

## Approaches

**A. Notifications hosts the activity.** SharedKernel would pull its running list out into a component. The bell
would render it above the inbox. The layout would skip `SerginActivityIndicator` when a module says it hosts activity.
One flag on the catalog, and the dependency direction is fine. The cost is a layout that must know that "someone else
shows activity", and a shell control that moves into a module.

**B. SharedKernel owns the merged panel, modules add sections (chosen).** The shell owns the button, the badge and
the modal. A new contract lets a module add a section, and Notifications adds the inbox through it. This is more
general, and the cost is a contract with one user today. The bell's Mark all read, its badge and its live reads move
behind that contract. **Picked by the user.** Reason: the panel is shell chrome like the drawer and the breadcrumbs,
so the shell owns it, and a module contributes to it the way it contributes nav entries.

**C. Keep two buttons, slimmed down.** Activity would become icon-only, show only while a run is unfinished, and drop
its Finished section. This is the cheapest option. It fixes the duplicate, but it fixes the crowding only while
nothing runs. Rejected.

## Design

### 1. The contract (`Sergin.SharedKernel.Modules`)

`ISerginWebUiModule` gains one default member:

```csharp
/// Sections this module adds to the app bar panel, below its Running block, in Order.
IReadOnlyCollection<SerginAppBarPanelSection> AppBarPanelSections => [];
```

`SerginAppBarPanelSection` is a `sealed record`:

| Member | Type | Meaning |
|---|---|---|
| `Heading` | `TextDefinition` | The section's heading in the panel, and its part of the button's label. |
| `Icon` | `string` | The section's icon. The button uses the icon of the lowest-`Order` section, or the activity icon when there is none. |
| `Order` | `int` | Sorts sections across modules. |
| `Watcher` | `Type` | A component the shell renders **always**, inside the button, while the panel is closed too. It renders no markup. It keeps the section's state live and reports the badge. |
| `Body` | `Type` | A component the shell renders inside the modal **only while it is open**. |
| `Actions` | `Type?` | An optional component the shell renders in the modal's action row, before Close. |
| `RecordsFinishedRuns` | `bool` | True when this section shows the user's finished task runs (the inbox does, through the `sys.task.*` kinds). When any section sets it, the panel drops the Finished section and Clear. |

`SerginUiModuleCatalog` collects `AppBarPanelSections` across modules, sorts them by `Order`, and checks each of the
three component types at start with the rule `AppBarComponents` uses: a public, non-abstract `IComponent` with a
parameterless constructor. It refuses a bad type, naming the module, the member and the type.

Why three components and not one: the body must not load while the panel is closed (the inbox's list), but the
watcher must (the unread count). Blazor renders a component where it is placed, so one component cannot be both in
the app bar and in the modal. The split also matches what Notifications already has: the bell's live reads, the inbox,
and the Mark all read button.

### 2. The shell panel (`Sergin.SharedKernel.Presentation.Blazor`)

`SerginAppBarPanel` replaces `SerginActivityIndicator` in `SerginMainLayout`, in the same position before the
`AppBarComponents` loop. It renders:

```
 app bar:   … [Scope: North ▾]   (◌🔔•)   [fa ▾]  (U) …
                                   │ │└ dot: some section reports something (unread)
                                   │ └─ icon: lowest-Order section's, else the activity icon
                                   └─── busy ring: a run is unfinished

 modal (MaxWidth.Small, Escape and backdrop close, as today):
 ┌ 🔔 Notifications ──────────────────────────────────┐
 │ RUNNING                          (only while a run │
 │  ⟳ Read profile   Device Mgmt     12:04   [Cancel] │  is unfinished)
 │    MTR-12  ▓▓▓▓▓▓░░░                               │
 │ NOTIFICATIONS                    (heading only when│
 │  • Read profile succeeded · MTR-9 · 11:58          │  two or more blocks show)
 │  • Planned maintenance on Friday · 09:10           │
 ├────────────────────────────────────────────────────┤
 │                      [Mark all read]   [Close]     │
 └────────────────────────────────────────────────────┘
```

- **The button** is an icon button, not today's text button, because the crowding is the point. Its `aria-label`
  and tooltip name what it shows: the running count when a run is unfinished, and each section's heading. The section's
  watcher gives its own part through the cascaded panel state (see below). `aria-haspopup="dialog"` and
  `aria-expanded` stay as they are today.
- **The busy ring** is an indeterminate `MudProgressCircular`, drawn around the icon while `RunningCount > 0`.
  **The dot** is the existing `MudBadge Dot="true"`, shown while any watcher reports something. The Running block adds
  no dot: the ring already says it.
- **The title** is the lowest-`Order` section's heading with its icon, or today's Activity heading when there is no
  section.
- **The body**, from top to bottom: the Running block (only while a run is unfinished), then each section's `Body` in
  `Order`. A block gets its overline heading only when two or more blocks are shown. This is the drawer's caption rule,
  and a single block needs no heading. With no section, the panel is today's indicator exactly: Running (with "Nothing
  running" when empty), then Finished and Clear while finished rows remain.
- **Actions:** each section's `Actions` component in `Order`, then Clear (only with no section that records finished
  runs, and only while finished rows remain), then Close.
- **Visibility:** the button renders once either the activity read or one watcher has loaded, and never for an
  anonymous viewer. A watcher whose read fails stops reporting and its body is not rendered. The panel still shows
  Running. Activity's failed read hides only the Running block and its ring.

**The activity logic is kept, not rewritten.** Everything `SerginActivityIndicator` does today stays: the first read
after the first interactive render, the `IRunNotifier` subscription with its one-second trailing reload, the five
second poll while a run is unfinished, Cancel, the time zone, the Clear watermark in `localStorage`, the once-per-
circuit "finished" snackbar, and the hand-over to `ActivityPanelState`. It moves into the panel. The builder can split
it: a `SerginRunningActivity` component for the rows, with the read loop either kept in the panel or moved into a
scoped circuit service. That split is the builder's call. The behaviour above is what is pinned.

`ActivityPanelState.OpenAsync()` (the started snackbar's "Show") opens the panel. That panel always shows the Running
block while the new run is unfinished, so "Show" still lands on the run.

### 3. Panel state given to sections

The panel cascades one `SerginAppBarPanelContext` (a fixed cascading value, shell-owned, in
`Sergin.SharedKernel.Presentation.Blazor`) to every watcher, body and actions component. It has:

- `ReportAsync(SerginAppBarPanelSection section, bool attention, string? label)` — a watcher's badge state and its
  part of the button's label ("3 unread"). `attention` drives the dot. The panel re-renders the button.
- `Hide(SerginAppBarPanelSection section)` — a watcher's failed read. Its body stops rendering and its report is
  dropped.
- `IsOpen` and `Close()` — a body closes the panel when the user follows a link, as `NotificationInbox`'s
  `OnOpened` does today.

How a component finds its own section record (a cascaded parameter, or the panel passing it through
`DynamicComponent.Parameters`) is the builder's call.

### 4. Notifications adds the inbox (Notifications module)

`NotificationsModule` drops `NotificationBell` from `AppBarComponents` and declares:

```csharp
public IReadOnlyCollection<SerginAppBarPanelSection> AppBarPanelSections =>
[
    new(NotificationsUiTexts.BellTitle, Icons.Material.Filled.Notifications, Order: 100,
        Watcher: typeof(NotificationPanelWatcher), Body: typeof(NotificationInbox),
        Actions: typeof(NotificationPanelActions), RecordsFinishedRuns: true),
];
```

The record is built in the Blazor RCL, next to `NotificationsNavigation`, for example a `NotificationsAppBar.Sections`
static. The module class returns it the way it returns `NavItems`, because the MudBlazor icon constant and the
component types live in the RCL.

- `NotificationPanelWatcher` is the bell without its markup. It derives from `NotificationLiveComponent` and reads
  `NotificationSummarySource`, keeping the bell's signal, poll and hide behaviour. It reports
  `attention: Unread > 0` with the `BellLabel` text. On a failed read it calls `Hide`.
- `NotificationInbox` is the body unchanged, except that it closes the panel through the cascaded context instead of
  its `OnOpened` callback. Keeping the parameter for other callers is the builder's call.
- `NotificationPanelActions` is the bell's Mark all read button, disabled while `Unread == 0`. It reads the count from
  the circuit's `NotificationSummarySource`, the same source the watcher reads.
- `NotificationBell` is deleted. Its texts (`BellTitle`, `BellLabel`, `MarkAllRead`) keep their keys, so no
  translation changes.

### 5. Finished runs

With the inbox present, a finished run shows only in the inbox. The Running block drops a row the moment its run
finishes, and the inbox row arrives on the next signal or poll. The once-per-circuit "finished" snackbar stays. It
is the immediate feedback, and it stays in place while the inbox row arrives.

**Known gap, accepted:** a cron run that succeeds or is cancelled raises no notification (the task alert table), so
with the inbox present it shows in neither block. It stays on the Task runs page (`/sys/tasks/runs`). This matches
the notification center's decision that routine scheduled successes are noise.

### 6. Texts

New shell texts are only those the merged button needs: the button's composed `aria-label`/tooltip (running count
plus the sections' labels) and the Running heading when shown beside a section. Reuse `TaskUiTexts.Activity.*` and
`NotificationsUiTexts.*` keys where the meaning holds. Both are already in the dev seed's `fa` rows. A new key needs a
`fa` row in `dev-seed.sql`, and the catalog pin (`catalog-keys.txt`) changes with it.

### 7. Tests

- `Shell/ActivityIndicatorRenderingTests` becomes `Shell/AppBarPanelRenderingTests` and keeps every case it pins
  (not prerendered, no badge with no runs, a failed load or an anonymous viewer rendering nothing, a notified change
  reloading, one snackbar per finished run, disposal unsubscribing and stopping the poll). New cases:
  - no section: Finished and Clear are shown as today;
  - a section with `RecordsFinishedRuns`: no Finished section and no Clear;
  - a watcher's report drives the dot and the label;
  - a watcher's `Hide` removes its body and keeps the panel;
  - headings appear only with two or more blocks;
  - the busy ring is shown only while a run is unfinished;
  - "Show" opens the panel.

  Over a test-only section in the test project, so SharedKernel's behaviour is pinned without the Notifications module.
- `Shell/NotificationBellRenderingTests` becomes the Notifications section's tests over the real host: the watcher's
  dot and label, Mark all read, the inbox closing the panel on a link, a failed summary hiding the section only.
- A catalog test: a bad `Watcher`/`Body`/`Actions` type stops start, naming the module, the member and the type.
- `PseudoLocaleSweepTests` stays green, which covers every new text.

### 8. Docs

Update this repo's `CLAUDE.md` (the Notifications bullet, the `Shell/` and `Tasks/` test lists, the app bar wording),
SharedKernel's `CLAUDE.md` "Tasks" (the activity indicator is now the panel's Running block), and the Notifications
module's `CLAUDE.md` (the bell is now a panel section). `ISerginWebUiModule.AppBarComponents`' doc comment ("after the
activity indicator") is updated to name the panel.

## Calls made in this design (not discussed, correct any)

- The button's icon is the lowest-`Order` section's (the bell when Notifications is installed). It is not a new
  neutral icon, because the bell is the icon users already know.
- No tabs: the Running block sits above the sections, because running runs are few and short-lived.
- Block headings only when two or more blocks show (the drawer's caption rule).
- The busy ring is shown instead of a running-count badge, so the dot has one meaning: something to read.
- The "finished" snackbar stays.
- The cron success and cancel gap is accepted, and the Task runs page covers it.
- Section order is a plain `int` across modules, like `SerginNavItem.Order`. Two sections with the same order are
  sorted by module order, not refused.

## Left to the builder

- Whether the activity read loop stays in the panel component or moves into a scoped circuit service, and how
  `SerginRunningActivity` is cut.
- How a section component receives its own `SerginAppBarPanelSection` record.
- The CSS for the busy ring around the icon button. It must keep the button's hit area, and an RTL layout must
  look right.
- Whether `NotificationInbox` keeps its `OnOpened` parameter.
- Test file names beyond those listed.
