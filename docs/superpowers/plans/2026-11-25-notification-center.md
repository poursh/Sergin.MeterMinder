# Notification Center Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A platform notification service. Any module declares notification kinds and raises them through the outbox. A new Notifications module stores them, works out who sees each one at read time, and shows a bell, an inbox, acknowledgement banners and admin messages.

**Architecture:** SharedKernel gets the contract: `NotificationKind`, `NotificationCatalog`, the `sk.notifications.raised.v1` integration event, `INotificationOutbox`, the four `sys.task.*` kinds raised when a run completes, and two shell slots. A new module, `Sergin.Administration.Notifications` (schema `nt`, its own repo, mounted as a submodule), consumes the event into `nt.notification`, keeps per-user receipts, and owns every page. Who sees an audience notification is decided in SQL from `IScopeDirectory` / `IScopedPermissionChecker.GetReachAsync`.

**Tech Stack:** .NET 10, EF Core + Npgsql (ltree), Dapper reads, MediatR, FluentValidation, Blazor Server + MudBlazor 9, xUnit + Testcontainers.

**Spec:** `docs/superpowers/specs/2026-11-25-notification-center-design.md`

## Global Constraints

- `TreatWarningsAsErrors`, `AnalysisMode=All`, SonarAnalyzer: write analyzer-clean code. A scaffolded migration needs its namespace changed to file-scoped by hand (IDE0161).
- Central Package Management: give `PackageReference` no `Version`. A new package goes in root `Directory.Packages.props`, alphabetical.
- Module identity: repo `poursh/Sergin.Administration.Notifications`, path `src/Modules/Administration/Notifications/`, projects `Sergin.Administration.Notifications.*`, schema `nt`, routes `/nt/`, texts `notifications.*`, permissions `permission.nt.*`. Nav: `SerginNavGroups.Administration`, caption "Notifications".
- Wire name `sk.notifications.raised.v1`. Kind names follow `<schema>.<root, kebab>.<event, kebab>`, and `sys` is reserved for SharedKernel.
- Task kinds: `sys.task.succeeded`, `sys.task.partly-failed`, `sys.task.failed`, `sys.task.cancelled`. All are `Normal`.
- Admin kind `nt.message`: title ≤ 200 and body ≤ 4000 characters, plain text. Permissions `permission.nt.messages.send` and `permission.nt.messages.read`.
- `Notification` is `Audited().SoftDeletable()`. It is **not** `Versioned()` and **not** `Scoped()`.
- Retention defaults to 90 days, in config key `Sergin:Notifications:Retention`. The summary poll runs every 60 s.
- Every visible text is declared (`TextDefinition`), with no literals. Placeholders are named.
- Blazor: put no `@code` blocks in `.razor` files. Inject `ISerginDispatcher`, never `ISender`. Every route starts with `/nt/`.
- Commits go under the user's git identity, ending with the `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` trailer. SharedKernel and Notifications changes are committed inside their own submodules. Root commits bump the pointers.
- Work in a git worktree, and run `git submodule update --init --recursive` in it first.
- Run every integration test with Docker running: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~<Folder>"`.

## Review Focus

1. **Recipient with grants both above and below the audience.** A user can hold a root viewer grant and a Feeder-1 operator grant at the same time. They must see a North message exactly once, and get a banner, because one of their grants is at or below North. Test `Reach_UserGrantedAboveAndBelow_SeesOnceWithBanner` (Task 8).
2. **The unread count counts only visible rows.** Take a user with 3 visible unread notifications and 2 notifications in a sibling region. The summary must say 3, and paging must not return a short page. Test `Summary_CountsOnlyVisible` (Task 8).
3. **A retracted or expired banner while the tab is open.** The banner must disappear on the next summary load and must not ask for acknowledgement. Test `Summary_RetractedImportant_NoBanner` (Task 8).
4. **Acknowledging something the user can't see.** A crafted `AcknowledgeCommand` with another region's id must answer not-found and write no receipt. Test `Acknowledge_OutOfReach_NotFound` (Task 9).
5. **Redelivery after a crash between consumer save and inbox stamp.** The same event delivered twice must give one row. Test `Consumer_SameEventTwice_OneRow` (Task 7).

---

## Part A — SharedKernel (inside `src/SharedKernel`, branch `notification-center`)

### Task 1: Notification kinds and catalog

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Notifications/NotificationKind.cs` (`NotificationKind`, `NotificationImportance` enum `Normal`/`Important`)
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Notifications/NotificationCatalog.cs`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Application/Aggregates/AggregateFeatureBuilder.cs`: add the `Notifications(...)` method and an internal `NotificationKinds` list on the non-generic base, next to `PermissionDefinitions`
- Modify: `AggregateFeatureRegistry`: add `NotificationsOf(Type root)`, read the same way as `PermissionsOf`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Hosts/SerginCoreExtensions.cs`: build and register `NotificationCatalog` as a singleton beside `PermissionCatalog`, from the same sources
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Notifications/NotificationCatalogTests.cs`, with probe types in `Notifications/NotificationTestTypes.cs`

**Interfaces:**
- Produces:
  - `NotificationKind.Create(string name, TextDefinition title, TextDefinition? body = null, NotificationImportance importance = NotificationImportance.Normal)`, with properties `Name`, `Schema` (read from the name), `Title`, `Body`, `Importance`. Equality is by `Name`.
  - `AggregateFeatureBuilder<TRoot>.Notifications(NotificationKind kind, params NotificationKind[] more)`.
  - `NotificationCatalog.FromSources(IEnumerable<ModuleConfigurationSource>)`, plus `NotificationCatalog.Empty`, `bool TryGet(string name, out NotificationKind kind)` and `IReadOnlyCollection<NotificationKind> Kinds`.
  - `NotificationCatalog.WithPlatformKinds(IEnumerable<NotificationKind>)`: SharedKernel's own kinds enter here (Task 3), the way `PermissionDefinition.AllPlatform` does.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Catalog_HoldsWhatAConfigurationDeclares()
    => NotificationCatalog.FromSources([Source(typeof(ProbeRootConfiguration))])
        .TryGet("pr.probe-root.happened", out var kind).ShouldBeTrue();          // kind.Title == ProbeTexts.HappenedTitle
[Fact] public void Catalog_RefusesSameNameFromTwoRoots()            // InvalidOperationException naming "pr.probe-root.happened" and both root types
[Fact] public void Catalog_RefusesNameOutsideModuleSchema()         // module "Probe" schema "pr", kind "dm.x.y" -> message names the kind and "pr"
[Fact] public void Catalog_RefusesSysFromAModule()                  // "sys.probe.x" from a module source -> refused
[Fact] public void Create_RefusesMalformedName()                    // "Bad Name" -> ArgumentException
[Fact] public void RealHost_StartsWithCatalog()                      // factory.Services.GetRequiredService<NotificationCatalog>() not null
```

(Use whatever assertion library the test project already uses. `Source(...)` is `ModuleConfigurationSource.FromTypes(...)`.)

- [ ] **Step 2: Run them and confirm they fail.** Run: `--filter "FullyQualifiedName~NotificationCatalogTests"`. Expected: build error, `NotificationKind` not found.
- [ ] **Step 3: Implement.** Copy the shape of `PermissionCatalog`'s refusals: the same source loop, and messages that name the offending type(s). A kind's texts must be in the text catalog. A missing text is already refused by the text scan, because the texts are public static members of the module's texts class, so no extra check is needed.
- [ ] **Step 4: Run the tests and confirm they pass.** Also run `dotnet build Sergin.MeterMinder.slnx`. Expected: 0 warnings.
- [ ] **Step 5: Commit** in `src/SharedKernel`: `feat: notification kinds and catalog`.

### Task 2: The raised event and `INotificationOutbox`

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Notifications/NotificationRaisedIntegrationEvent.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Notifications/NotificationRecipient.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Notifications/NotificationArgument.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Notifications/NotificationSubject.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Data.EFCore/Notifications/INotificationOutbox.cs`, plus `NotificationOutbox.cs` (internal)
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Data.EFCore/Outbox/OutboxWriter.cs`: extract the "add one `OutboxMessage` for an `IIntegrationEvent`" body into an internal `OutboxMessageFactory`, which both callers use
- Register `INotificationOutbox` as scoped wherever `IOutboxWriter` is registered
- Test: `tests/.../Notifications/NotificationOutboxTests.cs`, using the existing `OutboxTestHost` test context

**Interfaces:**
- Produces:
  - `[IntegrationEventName("sk.notifications.raised.v1")] public sealed record NotificationRaisedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, string Kind, NotificationRecipient Recipient, IReadOnlyList<NotificationArgument> Arguments, NotificationSubject? Subject, string? Href, NotificationImportance Importance, DateTime? ExpiresAtUtc) : IIntegrationEvent`.
  - `NotificationRecipient`: a record with `Guid? UserId`, `Guid? AudienceScopeId`, `string? RequiredPermission`, and factories `ForUser(Guid)` and `ForAudience(Guid scopeId, PermissionDefinition? permission = null)`. Exactly one of `UserId` / `AudienceScopeId` is set; check this in the constructor. It is flat on purpose, so it serializes plainly.
  - `NotificationArgument(string Name, string Value, bool IsText)`, with factories `Data(name, value)` and `Text(name, TextDefinition)`. `Value` holds the text key when `IsText` is true.
  - `NotificationSubject(string Schema, string Root, Guid Id)`. `Root` is the root type's `Name`.
  - `INotificationOutbox.Raise(IOutboxDbContext context, NotificationKind kind, NotificationRecipient recipient, IReadOnlyList<NotificationArgument> arguments, NotificationSubject? subject = null, string? href = null, NotificationImportance? importance = null, DateTime? expiresAtUtc = null)`. It adds the row to `context.OutboxMessages` and does not save. It throws `InvalidOperationException` when `kind` is not in `NotificationCatalog`. `importance` defaults to `kind.Importance`.
  - Translator path, for producers with an aggregate: a translator returns `NotificationRaisedIntegrationEvent` directly. There is no new API.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task Raise_RowRidesTheCallersSave()          // Raise then SaveChangesAsync -> one outbox_messages row, type "sk.notifications.raised.v1"
[Fact] public async Task Raise_RolledBack_LeavesNoRow()          // inside BeginTransaction, Raise + Save, Rollback -> zero rows
[Fact] public void Raise_UndeclaredKind_Throws()                 // NotificationKind.Create("pr.x.y", ...) not registered -> InvalidOperationException naming "pr.x.y"
[Fact] public async Task Event_RoundTripsThroughSerializer()     // serialize + deserialize: Recipient, Arguments (IsText), Subject equal
[Fact] public void Recipient_RefusesBothOrNeither()              // new NotificationRecipient(null, null, null) -> ArgumentException
```

- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** Correlation and causation come from `IntegrationEventContextAccessor`, exactly as `OutboxWriter` does it today.
- [ ] **Step 4: Run them and confirm they pass,** together with the existing `Events/` folder, which must stay green after the `OutboxWriter` extraction.
- [ ] **Step 5: Commit**: `feat: notification raised event and outbox`.

### Task 3: Task alerts

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Tasks/TaskNotifications.cs`: the four kinds, plus the rule
- Modify: `src/SharedKernel/Sergin.SharedKernel.Application/Tasks/TaskTexts.cs`: add the kinds' title and body texts
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Data.EFCore/Tasks/EfTaskStore.cs`: in `CompleteRunIfFinishedAsync`, after `run.Complete(...)` and before `SaveChangesAsync`, ask the rule and `Raise` on `context` when it says to
- Modify: `TasksRegistration.cs` (or wherever `ITasksDbContext` is registered): add the start guard
- Modify: `SerginCoreExtensions`: add `TaskNotifications.Kinds` through `NotificationCatalog.WithPlatformKinds`
- Test: `tests/.../Tasks/TaskNotificationRuleTests.cs`, `tests/.../Tasks/TaskNotificationStoreTests.cs` (over `TasksDbContext`, which must now implement `IOutboxDbContext`; add that to the test context), `tests/.../Tasks/TaskOutboxGuardTests.cs`

**Interfaces:**
- Consumes: `INotificationOutbox` (Task 2), `RunOutcomes.Of(...)` (`Tasks/RunOutcome.cs`), and `TaskRun` / `TaskRunItem` fields (`Trigger`, `ActingUserId`, `CommandName`, `ScopeId`, counts, `TargetId`, `TargetLabel`, `ErrorCode`, `ErrorDescription`).
- Produces:
  - `TaskNotifications.Succeeded`, `.PartlyFailed`, `.Failed`, `.Cancelled` (`NotificationKind`) and `IReadOnlyList<NotificationKind> Kinds`.
  - `static NotificationKind? TaskNotifications.KindFor(TaskRunTrigger trigger, RunOutcome outcome)`.
  - Arguments `Task` (Text: the task's label key from `ITaskLabels`, or Data: the command name), `Target` (Data: the target label, or Data: the record count), `Error` (Data: the first error description, only for Failed and PartlyFailed).
  - Subject: `(store.Schema, root name, item.TargetId)` for a one-record run with a target. Otherwise `Href = $"/sys/tasks/runs?run={run.Id}"`. The builder checks the Task runs page's query parameter name and uses that one.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData(TaskRunTrigger.Manual, RunOutcome.Succeeded, "sys.task.succeeded")]
[InlineData(TaskRunTrigger.Manual, RunOutcome.Cancelled, "sys.task.cancelled")]
[InlineData(TaskRunTrigger.Once, RunOutcome.PartlyFailed, "sys.task.partly-failed")]
[InlineData(TaskRunTrigger.ScheduleNow, RunOutcome.Failed, "sys.task.failed")]
[InlineData(TaskRunTrigger.Schedule, RunOutcome.Succeeded, null)]
[InlineData(TaskRunTrigger.Schedule, RunOutcome.Cancelled, null)]
[InlineData(TaskRunTrigger.Schedule, RunOutcome.PartlyFailed, "sys.task.partly-failed")]
[InlineData(TaskRunTrigger.Schedule, RunOutcome.Failed, "sys.task.failed")]
[InlineData(TaskRunTrigger.Manual, RunOutcome.Skipped, null)]
public void KindFor_FollowsTheTable(TaskRunTrigger trigger, RunOutcome outcome, string? expected)

[Fact] public async Task Complete_FailedOneRecordRun_WritesOneRaisedRow()   // recipient UserId == ActingUserId, Subject.Id == TargetId, importance Normal
[Fact] public async Task Complete_CronSucceeded_WritesNoRow()
[Fact] public async Task Complete_NotYetFinished_WritesNoRow()
[Fact] public void Host_RefusesTasksContextWithoutOutbox()                    // a test context implementing ITasksDbContext only -> start throws naming the context type
[Fact] public void AllTaskKinds_AreNormal()
```

(Enum member names must match the real `TaskRunTrigger`. Check them before writing.)

- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** The raise happens inside the existing lock transaction, before the existing `SaveChangesAsync`, so both commit or neither does.
- [ ] **Step 4: Run the `Tasks` folder and the `Events` folder. Confirm they pass,** with every existing task test still green.
- [ ] **Step 5: Commit**: `feat: task runs raise notifications`.

### Task 4: Shell slots

**Files:**
- Modify: `src/SharedKernel/Sergin.SharedKernel.Modules/ISerginWebUiModule.cs`: add `IReadOnlyCollection<Type> AppBarComponents => [];` and `IReadOnlyCollection<Type> PageBannerComponents => [];`
- Modify: `SerginUiModuleCatalog`: collect both lists in module order, and refuse a type that is not a parameterless `IComponent`, naming the module and the type
- Modify: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Layout/SerginMainLayout.razor`: render each app-bar type with `<DynamicComponent>` right after `<SerginActivityIndicator />`, and each banner type above the breadcrumb `SectionOutlet`
- Test: `tests/.../Shell/ShellSlotRenderingTests.cs`, with a probe module whose two probe components render a marker

**Interfaces:**
- Produces: `ISerginWebUiModule.AppBarComponents`, `ISerginWebUiModule.PageBannerComponents`, `SerginUiModuleCatalog.AppBarComponents`, `SerginUiModuleCatalog.PageBannerComponents`.

- [ ] **Step 1: Write the failing tests:** `AppBarSlot_RendersModuleComponent`, `BannerSlot_RendersAboveBreadcrumbs` (the marker's index is lower than the breadcrumb strip's), `NoModuleSlots_RendersNothingExtra`, and `Catalog_RefusesNonComponentType`.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run them with the `Shell` folder. Confirm they pass.**
- [ ] **Step 5: Commit**: `feat: app bar and banner slots for modules`. Then update `src/SharedKernel/.claude/CLAUDE.md` with a "Notifications" section (contract, catalog refusals, task alert table, shell slots) and commit it as `docs: notifications contract`. Push the branch and open a PR in `poursh/Sergin.SharedKernel`. Bump the root pointer on the root worktree branch.

## Part B — Notifications module (new repo)

### Task 5: Repo, scaffold and host wiring

**Files:**
- Create the repo. Ask the user for visibility first (the default is private): `gh repo create poursh/Sergin.Administration.Notifications --private --add-readme --license <same as Settings'>`
- Add the submodule, with the section name matching the path: `git submodule add https://github.com/poursh/Sergin.Administration.Notifications.git src/Modules/Administration/Notifications`
- Run `/add-module` with name `Notifications`, schema `nt`, namespace root `Sergin.Administration.Notifications`, and a Blazor RCL. Use the Settings module as the template for the embed-only layout: no solution or props files, the `.gitignore` with `/publish/` anchored, LICENSE, README.
- Modify: `Sergin.MeterMinder.slnx` (folder `/src/Modules/Administration/Notifications/`, plus the nested Presentation folder), `src/Hosts/Sergin.MeterMinder.Hosts.All/Sergin.MeterMinder.Hosts.All.csproj` (two `ProjectReference`s: the composition root and the RCL), and `Program.cs` (`new NotificationsModule()`)
- `NotificationsDbContext` implements `IOutboxDbContext` and calls `ApplyOutbox()`. `InitialCreate` holds the outbox and inbox tables only.
- Test: extend `tests/.../Shell/ModulePageRenderingTests.cs` with a placeholder `/nt/inbox` page that renders

**Interfaces:**
- Produces: `NotificationsModule` (`Schema = "nt"`, `NavGroup = SerginNavGroups.Administration`, `NavCaption = NotificationsUiTexts.MenuTitle`), `NotificationsDbContext`, `INotificationsUnitOfWork`, and the marker classes for the Application, Contracts, Configurations and Blazor assemblies.

- [ ] **Step 1: Ask the user to confirm the repo's visibility, then create it.**
- [ ] **Step 2: Scaffold with `/add-module`,** convert the migration to a file-scoped namespace, and add the submodule, slnx and host references.
- [ ] **Step 3: Run `dotnet build Sergin.MeterMinder.slnx`.** Expected: 0 warnings, 0 errors.
- [ ] **Step 4: Run the `Shell` folder.** Expected: pass, including the new `/nt/inbox` render.
- [ ] **Step 5: Commit** in the module repo (`feat: scaffold Notifications module`), push, and commit the root changes (`feat: compose Notifications module`).

### Task 6: The notification aggregate and storage

**Files** (all under `src/Modules/Administration/Notifications/`):
- Create: `…Domain/Notifications/Notification.cs`, with `NotificationId`, `NotificationRecipientKind` and `NotificationImportance` (reuse SharedKernel's enum) as trailing records or enums in the same file
- Create: `…Domain/Notifications/Receipts/NotificationReceipt.cs` (child entity)
- Create: `…Domain/Notifications/INotificationRepository.cs`
- Create: `…Application.Configurations/Notifications/NotificationAggregateFeatureConfiguration.cs` (`Audited().SoftDeletable()`, `Texts`, `Named`, `Permissions(MessagePermissions.Send, MessagePermissions.Read)`, `Notifications(MessageNotifications.Message)`), plus `MessagePermissions.cs`, `NotificationTexts.cs` and `MessageNotifications.cs`
- Create: `…Infrastructure.Data/Notifications/NotificationConfiguration.cs`, `Receipts/NotificationReceiptConfiguration.cs`, the converters and the migration `AddNotifications`
- Create: `…Infrastructure/Notifications/NotificationRepository.cs` (`EfRepository<Notification, NotificationId>`)
- Test: `tests/.../Notifications/NotificationModelTests.cs`

**Interfaces:**
- Produces:
  - `Notification.FromRaised(NotificationRaisedIntegrationEvent e, string? audienceScopePath)`.
  - `Notification.CreateMessage(Guid audienceScopeId, string audienceScopePath, MessageTitle title, MessageBody body, NotificationImportance importance, DateTime? expiresAtUtc, DateTime now)`, using `MessageTitle.MaxLength = 200` and `MessageBody.MaxLength = 4000`.
  - `ErrorOr<Success> Notification.MarkRead(UserId user, DateTime now)` and `ErrorOr<Success> Notification.Acknowledge(UserId user, DateTime now)`. Both are idempotent: they upsert the receipt and keep the first timestamps.
  - Table `nt.notification`: columns as in spec §4, a CHECK `ck_notification_one_recipient`, a unique index on `source_event_id` (partial: `IS NOT NULL`), and a GiST index on `audience_scope_path`.
  - Table `nt.notification_receipt`, keyed by `(notification_id, user_id)`.
  - `MessageNotifications.Message` is `NotificationKind.Create("nt.message", …)`. Its texts are the literal-text placeholders `"{Title}"` / `"{Body}"`. Rendering (Task 8) takes the stored `title`/`body` for this kind.
  - `MessagePermissions.Send` is `permission.nt.messages.send`; `MessagePermissions.Read` is `permission.nt.messages.read`.

- [ ] **Step 1: Write the failing tests:** `Model_HasOneRecipientCheck` (an insert with both recipients set fails with 23514), `Model_HasNoRowVersion`, `Model_IsAuditedAndSoftDeletable`, `Model_SourceEventIdUnique` (23505), and `MarkRead_Twice_KeepsFirstTimestamp` (a domain unit test, in the UserAccess-style unit test project or a new one; the builder picks).
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement,** scaffold `AddNotifications` and convert its namespace.
- [ ] **Step 4: Run them and confirm they pass.** Add `"nt."`-schema checks to `Aggregates/AggregateFeatureGuardTests` if that folder enumerates modules.
- [ ] **Step 5: Commit** in the module repo: `feat: notification aggregate and tables`.

### Task 7: Consumer

**Files:**
- Create: `…Application/Notifications/Consumers/NotificationRaisedHandler.cs`: `InboxIntegrationEventHandler<NotificationRaisedIntegrationEvent, INotificationsUnitOfWork>`
- Create: `…Application/Notifications/IScopePathLookup.cs`, or reuse SharedKernel's `IScopePathResolver` if it is public. Check first.
- Test: `tests/.../Notifications/NotificationConsumerTests.cs`, driving the relay manually as `OutboxRelayTests` does

**Interfaces:**
- Consumes: Task 2's event, Task 6's `Notification.FromRaised` and `INotificationRepository.Insert`, and `INotificationSignal.Publish` (Task 11; until then, the test registers a no-op).
- Produces: one `nt.notification` row per event. `source_event_id` is the event id. The audience path is resolved from the scope id when the row is written.

- [ ] **Step 1: Write the failing tests:** `Consumer_UserRecipient_StoresRow`, `Consumer_AudienceRecipient_StoresScopePath`, `Consumer_SameEventTwice_OneRow`, `Consumer_UnknownAudienceScope_StoresNothingAndLogs` (the scope was deleted before delivery, so the row is skipped and the delivery is not retried), and `TaskRun_EndToEnd_LandsInNt` (a failed dm task run, then a relay pass, then a row in `nt.notification` for the acting user).
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run them and confirm they pass.**
- [ ] **Step 5: Commit**: `feat: consume raised notifications`.

### Task 8: Reads, reach and rendering

**Files:**
- Create: `…Application.Contracts/Notifications/Commands/GetMine/GetMyInboxQueryCommand.cs` (`ListQuery<InboxItem>`, with `UnreadOnly`, `Kind?`) and `InboxItem.cs`
- Create: `…Application.Contracts/Notifications/Commands/GetSummary/GetMyNotificationSummaryQuery.cs` and `NotificationSummary.cs`
- Create: the handlers in `…Application/Notifications/Commands/GetMine/` and `GetSummary/`, plus `NotificationReach.cs` (it builds the reach parameters)
- Create: `…Infrastructure/Notifications/Repositories/Queries/NotificationQueryRepository.cs`, holding the SQL
- Create: `…Application/Notifications/NotificationRenderer.cs`: kind, arguments and culture in; title and body out, through `NotificationCatalog` and `IStringLocalizer`
- Test: `tests/.../Notifications/NotificationReachTests.cs` (on an `RbacScenario` tree: Company > North > Feeder 1/2, South) and `NotificationRenderingTests.cs`

**Interfaces:**
- Consumes: `IScopeDirectory.GetReachableAsync`, `IScopedPermissionChecker.GetReachAsync(userId, permission)` → `ScopeReach` (entries `ScopeReachEntry(ScopeId, Path, IncludeSubtree)`), and `IUserContext`.
- Produces:
  - `InboxItem(Guid Id, string Kind, string Title, string? Body, NotificationImportance Importance, DateTime RaisedAtUtc, bool IsRead, bool NeedsAcknowledge, string? Href)`. `Href` is resolved through `NotificationLinkResolver` (Task 11). Leave it null until then.
  - `NotificationSummary(int UnreadCount, InboxItem? Banner)`.
  - Reach SQL rules, from spec §5:
    - A **user** row: `recipient_user_id = @UserId`.
    - **Liveness first.** An audience row is a candidate only when its `audience_scope_id` is in the caller's live reachable set, or its path is an ancestor of a reachable scope's path (`audience_scope_path @> r.path`, for a reader granted below). The reachable set comes from `IScopeDirectory.GetReachableAsync()`, which lists live scopes only, each grant expanded to its subtree. A soft-deleted audience scope is in no one's list, so it drops out (`Reach_DeletedScope_Hidden`). No join to `ua`.
    - **Permission arm.** A row with `required_permission` also needs an entry `e` of `GetReachAsync(user, permission)` that matches. It matches when `audience_scope_path <@ e.Path` and `e.IncludeSubtree` is true, or when `audience_scope_path = e.Path` and it is false. It also matches when `e.Path <@ audience_scope_path` (granted below).
    - **Banner** only for a user row, or when the reader holds a qualifying grant at or below the audience (`r.path <@ audience_scope_path`, or `e.Path <@ audience_scope_path` for the permission arm).
    - Always: `deleted_at_utc IS NULL` and `(expires_at_utc IS NULL OR expires_at_utc > now())`.
  - Count and page come from one `QueryMultipleAsync` with the same `WHERE`.
- Rendering: for `nt.message`, the stored `title`/`body`. Otherwise the kind's texts, with arguments replaced: a `Text` argument is localized first, and a `Data` argument is used as stored. A kind no longer in the catalog renders `NotificationTexts.UnknownKind`.

- [ ] **Step 1: Write the failing tests**

```csharp
Reach_UserRecipient_OnlyThatUser
Reach_ScopeAudience_FeederOperatorSees          // grant below North
Reach_ScopeAudience_NorthManagerSees            // grant at
Reach_ScopeAudience_RootAdminSeesWithoutBanner  // grant above: in inbox, Summary.Banner null
Reach_ScopeAudience_SouthUserDoesNotSee
Reach_LaterJoiner_Sees                          // grant created after the notification
Reach_RevokedGrant_Hidden
Reach_PermissionAudience_HolderWithoutPermission_DoesNotSee
Reach_PermissionAudience_GrantAboveWithPermission_Sees
Reach_DeletedScope_Hidden
Reach_UserGrantedAboveAndBelow_SeesOnceWithBanner   // Review Focus 1
Summary_CountsOnlyVisible                            // Review Focus 2
Summary_RetractedImportant_NoBanner                  // Review Focus 3
Summary_BannerIsOldestUnacknowledgedImportant
Inbox_PagesWithMixedRecipients                       // 25 visible + 10 invisible, page size 10 -> 3 pages, Total 25
Render_TextArgumentInReaderCulture                   // fa culture, task label rendered from fa translation
Render_UnknownKind_FallsBack
```

- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** Pass each required permission's reach as a parallel pair of arrays (`permission text[]`, `path ltree[]`) to keep the SQL static. Add the scoped `#pragma warning disable S2077` only if the SQL is composed.
- [ ] **Step 4: Run them and confirm they pass.**
- [ ] **Step 5: Commit**: `feat: inbox reads with read-time reach`.

### Task 9: Read and acknowledge commands

**Files:**
- Create: in `…Application.Contracts/Notifications/Commands/`, `MarkRead/MarkNotificationsReadCommand.cs` (`IReadOnlyList<NotificationId> Ids`), `MarkAllRead/MarkAllNotificationsReadCommand.cs` and `Acknowledge/AcknowledgeNotificationCommand.cs`. Each gets a handler and a validator in `.Application`. They need no command configuration (no permission). Each carries an `ISystemCommand`-style type, or no type: check `CommandTypeGuard` for what an own-state command should implement, and mark it `NotShown` where needed so `FieldTextGuard` passes.
- Test: `tests/.../Notifications/NotificationReceiptTests.cs`

**Interfaces:**
- Consumes: Task 8's reach predicate, exposed as `INotificationQueryRepository.VisibleIdsAsync(UserId, IReadOnlyCollection<NotificationId>, NotificationReach, ct)`, and Task 6's `MarkRead` / `Acknowledge`.
- Produces: receipts for the caller only. An id the caller can't see answers `Error.NotFound()`.

- [ ] **Step 1: Write the failing tests:** `MarkRead_DecrementsUnread`, `MarkRead_IsPerUser` (user B's count is unchanged), `MarkAllRead_OnlyVisible`, `Acknowledge_ClearsBanner_ShowsNext`, `Acknowledge_OutOfReach_NotFound` (Review Focus 4), and `Acknowledge_Twice_Succeeds`.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** Each handler publishes `INotificationSignal` for the caller after saving.
- [ ] **Step 4: Run them and confirm they pass.**
- [ ] **Step 5: Commit**: `feat: mark read and acknowledge`.

### Task 10: Admin messages

**Files:**
- Create: in `…Application.Contracts/Notifications/Commands/`, `Send/SendMessageCommand.cs` (`ICreateCommand<Notification, NotificationId>`; constructor `(Guid AudienceScopeId, MessageTitle Title, MessageBody Body, NotificationImportance Importance, DateTime? ExpiresAtUtc)`), `Retract/RetractMessageCommand.cs` (`IDeleteCommand<Notification, NotificationId>`), `GetList/GetMessageListQueryCommand.cs` + `GetMessageListItem.cs` + `MessageListFields.cs`, and `GetOne/GetMessageByIdQueryCommand.cs` + `MessageQueryResponse.cs`
- Create: the handlers and validators, and the configurations in `.Application.Configurations`: Send and Retract `RequirePermissions(MessagePermissions.Send)`; the list and GetOne `RequirePermissions(MessagePermissions.Read)`. The handlers check `IScopeAuthorization` on `AudienceScopeId` explicitly. `Retract` needs no `WithoutExpectedVersion()`, because the root isn't versioned.
- Create: `…Presentation.Blazor/Notifications/NotificationViewConfiguration.cs` and the pages `/nt/messages`, `/nt/messages/{Id:guid}` and `/nt/messages/new` (generated views). The audience scope picker comes from the existing scope-tree picker component the move dialog uses, or a `MudSelect` over `IScopeDirectory` if none is reusable.
- Create: the nav entry "Messages" (Order 500, `RequiredPermission = MessagePermissions.Read`)
- Create: `…Presentation.WebApi` endpoints for Send, Retract, GetList and GetOne (live but unhosted, per the root CLAUDE.md)
- Test: `tests/.../Notifications/MessageCommandTests.cs` and `tests/.../Aggregates/GeneratedMessageViewTests.cs`

**Interfaces:**
- Consumes: `Notification.CreateMessage` (Task 6) and the reach parameters (Task 8).
- Produces: `GetMessageListItem(Guid Id, Guid AudienceScopeId, string ScopeName, bool ScopeDeleted, string Title, NotificationImportance Importance, string SentBy, DateTime SentAtUtc, DateTime? ExpiresAtUtc, int ReadCount, int AcknowledgedCount)`. The admin list's reach uses `GetReachAsync(caller, MessagePermissions.Read)` with the "at or above" arm only. A message to a deleted scope is listed with `ScopeDeleted = true` to holders whose reach entry paths contain its stored path.

- [ ] **Step 1: Write the failing tests:** `Send_RegionalManager_ToOwnRegion_Succeeds`, `Send_RegionalManager_ToParent_Forbidden`, `Send_TitleTooLong_ValidationError` (201 characters → code `Title`), `Send_Important_ShowsBannerToFeederOperator`, `Retract_HidesFromInboxes`, `Retract_Twice_NotFound`, `AdminList_NorthAdmin_SeesNorthOnly`, `AdminList_RootAdmin_SeesAllWithDeletedMarked`, `GetOne_OutOfReach_NotFound`, and `Send_ExpiresAt_HiddenAfterExpiry` (use `TimeProvider` or the clock the platform uses). Then the generated view tests: `MessagesList_Renders`, `SendForm_ValidatesTitle`, and `Detail_ShowsCounts`.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run them, plus `Commands/` and `Aggregates/`, since the guards enumerate every module. Confirm they pass.**
- [ ] **Step 5: Commit**: `feat: admin messages`.

### Task 11: Live signal, bell, banner, inbox page and links

**Files:**
- Create: `…Application/Notifications/INotificationSignal.cs` and `NotificationSignal.cs` (singleton). Copy `RunNotifier`'s shape, including the `ExecutionContext` capture, and add `PublishBroadcast()`.
- Create: `…Presentation.Blazor/Notifications/Components/NotificationBell.razor{,.cs}`, `NotificationBanner.razor{,.cs}` and `NotificationLinkResolver.cs` (`Subject` → detail route through the generated-view registry; `Href` used as given)
- Create: `…Presentation.Blazor/Notifications/Pages/InboxPage.razor{,.cs}` at `/nt/inbox`, replacing the Task 5 placeholder
- Modify: `NotificationsModule`: `AppBarComponents => [typeof(NotificationBell)]` and `PageBannerComponents => [typeof(NotificationBanner)]`
- Create: `…Presentation.Blazor/Notifications/NotificationsUiTexts.cs` (bell aria label, "Mark all read", "Open inbox", "Acknowledge", the empty state, the filters)
- Test: `tests/.../Shell/NotificationBellRenderingTests.cs`, `NotificationBannerRenderingTests.cs`, `tests/.../Notifications/NotificationSignalTests.cs` and `InboxPageTests.cs`

**Interfaces:**
- Consumes: `GetMyNotificationSummaryQuery`, `GetMyInboxQueryCommand`, the commands from Task 9, and the slots from Task 4.
- Produces: the bell and banner components. The poll interval comes from `NotificationOptions.SummaryPollInterval` (default 60 s, `Sergin:Notifications:SummaryPollInterval`).
- Behaviour, copied from `SerginActivityIndicator`: nothing is rendered while prerendering or for an anonymous viewer. Load after the first render. Subscribe to the user's signal and to the broadcast. Reload at most once a second, single-flight. Dispose to unsubscribe and stop the poll. A failed load hides the component and is logged.

- [ ] **Step 1: Write the failing tests:** `Bell_NotPrerendered`, `Bell_ShowsUnreadBadge`, `Bell_SignalReloads`, `Bell_Dispose_Unsubscribes`, `Banner_ShowsImportantUnacknowledged`, `Banner_Acknowledge_ShowsNext`, `Banner_RootAdminRegionalMessage_NotShown`, `Signal_CapturesSubscriberCulture`, `Inbox_OpenItem_MarksReadAndLinks`, `Link_SubjectResolvesToDetailRoute` (a dm device subject → `/dm/devices/{id}`), and `Link_HrefUsedAsGiven`.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** Make the consumer (Task 7) and the Send command (Task 10) publish to the signal: per user for a user row, broadcast for an audience row.
- [ ] **Step 4: Run the `Shell` and `Notifications` folders. Confirm they pass.**
- [ ] **Step 5: Commit**: `feat: bell, banner and inbox`.

### Task 12: Retention, scope moves and the deleted-scope rule

**Files:**
- Create: `…Infrastructure/Notifications/NotificationPurgeService.cs` (a `BackgroundService`) and `NotificationOptions.cs`, with a validator naming the bad key (`Retention`, default `90.00:00:00`; `PurgeInterval`, default `01:00:00`; `SummaryPollInterval`, default `00:01:00`)
- Modify: scope-path upkeep for `audience_scope_path`. Either extend SharedKernel's `ScopePathRewriteHandler<TContext>` with a hook for extra ltree columns (a SharedKernel follow-up commit on the Part A branch), or handle `ScopesMovedIntegrationEvent` in the module with its own `InboxIntegrationEventHandler`. Prefer the second, which keeps SharedKernel unchanged.
- Test: `tests/.../Notifications/NotificationPurgeTests.cs`, `NotificationScopeMoveTests.cs` and `NotificationOptionsTests.cs`

**Interfaces:**
- Produces: the purge rule. Hard-delete rows (and their receipts, by cascade) where `expires_at_utc < now()`, or where `raised_at_utc < now() - Retention` and the row is not an unacknowledged Important audience row still inside expiry. A soft-deleted (retracted) row is purged once older than `Retention`.

- [ ] **Step 1: Write the failing tests:** `Purge_RemovesExpired`, `Purge_RemovesOlderThanRetention`, `Purge_KeepsRecent`, `ScopeMove_RewritesAudiencePath` (move Feeder 1 under South: a Feeder-1 message now reaches a South manager), and `Options_BadRetention_FailsStartNamingKey`.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run them and confirm they pass.**
- [ ] **Step 5: Commit**: `feat: notification retention and scope moves`.

### Task 13: Texts, seed, sweep, docs and final run

**Files:**
- Modify: `docker-compose/.files/seed/dev-seed.sql`: add the `fa` translations for every new key (`notifications.*` and the new `common.*` / `sys` task kind keys). In the per-run block, add `permission.nt.messages.send` and `permission.nt.messages.read` to `region-manager`. In the demo block, add one Important message to North Region.
- Modify: `tests/.../Localization/PseudoLocaleSweepTests.cs` (add `/nt/inbox`, `/nt/messages`, `/nt/messages/new`, `/nt/messages/{id}`) and `tests/.../Localization/catalog-keys.txt` / `Commands/Types/MigrationPinTests` if they enumerate keys or commands
- Create: `src/Modules/Administration/Notifications/.claude/CLAUDE.md` (module reference, written in the style of Settings')
- Modify: root `.claude/CLAUDE.md` (Overview: four modules; composition: `new NotificationsModule()`; the submodule list; nav) and `README.md`, if it lists the modules

- [ ] **Step 1: Run the sweep and the pins.** Expected: they fail until the keys and routes are added.
- [ ] **Step 2: Add the seed, sweep routes, pins and docs.**
- [ ] **Step 3: Run the full suite:** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj` and `dotnet test tests/Sergin.Administration.UserAccess.UnitTests/...`. Expected: all pass, with only the existing TickerQ licence skips.
- [ ] **Step 4: Check by hand in a headless browser** (`dotnet run`, DevUser mode, seeded). The bell shows a badge, the North banner shows and Acknowledge clears it, a failed Read profile run raises a bell item that links to the device, and `/nt/messages/new` sends.
- [ ] **Step 5: Commit** in the module repo and in the root, push, and open the PRs: the module repo (initial), then this repo (bumping the SharedKernel and Notifications pointers), each linking the SharedKernel PR.
