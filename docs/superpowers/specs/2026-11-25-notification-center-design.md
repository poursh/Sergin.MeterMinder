# Notification center — design

Date: 2026-11-25. Status: draft for approval.

## Intent

Users need one place, kept across sessions and restarts, where things addressed to them land. It is a **platform
service**: any module, about any of its entities, can notify people, the same way any module can declare a
permission or a text. The first two producers are:

1. **Task alerts** — a task run a user owns finished or failed. Today the activity indicator shows this live, but it
   forgets after 24 hours, "Clear" is per browser (`localStorage`), and nothing survives a closed tab.
2. **Admin messages** — an administrator writes to everyone working in a part of the scope tree
   ("North Region: maintenance tonight 22:00").

Later producers are expected, e.g. DeviceManagement ("device MTR-12 went offline", to everyone who may read that
device) or UserAccess ("you were granted Operator on North Region", to that user).

Success: a user opening the app sees an unread count on a bell, opens an inbox listing every kind, marks them read;
an important notification appears as a banner they must acknowledge before it goes away.

## Goals

- A **generic notification contract** in SharedKernel: a producer module declares its notification kinds and their
  texts once, and raises a notification through the outbox in the same save as its own change.
- A persisted per-user inbox over every kind, read/unread, with a link to the record it is about.
- Three ways to address a notification: **one user**, **a scope subtree**, or **a scope subtree plus a required
  permission**. Scope recipients are worked out at read time, so a later joiner sees it and someone who loses the
  grant stops seeing it.
- **Important** notifications show as a banner until the user **acknowledges** them.
- Admin messages: sending is permission-checked on the target scope.
- Live: the bell count and banner refresh without reload while the tab is open.

## Non-goals

- Email, SMS, push, or any channel outside the app.
- Per-user preferences, muting, or subscribing to kinds.
- Collapsing repeats (ten "device offline" for the same device stay ten rows). A producer avoids floods itself.
- Addressing named roles, or lists of named users other than one.
- Replies, threads, attachments, rich text.
- Replacing the activity indicator: it stays the live progress view; the inbox is the record.

## Anti-goals (would be a failure even if it works)

- A notification reaching someone whose grants do not reach its scope, or who lacks its required permission
  (a leak across regions, or a viewer told about a record they cannot open).
- A user flooded by alerts: every successful cron run must **not** produce an alert.
- A notification lost because the process restarted between the producer's save and the inbox write.
- A banner that blocks the app or can't be dismissed by acknowledging.
- A producer having to reference the Notifications module, or the shell having to know about it.

## Constraints

- Platform rules from the root `CLAUDE.md`: module per schema, outbox for cross-module effects, generated views,
  declared texts, scoped RBAC through `IScopeAuthorization`, `TreatWarningsAsErrors`.
- The Notifications module is its **own repo, mounted as a submodule** like Settings (embed-only, no props or
  solution of its own), under `src/Modules/Administration/Notifications/`.
- A producer depends only on SharedKernel; a host without the Notifications module still composes (notifications
  are written to the outbox and find no consumer).
- Task runs are stored per module context (`EfTaskStore`); the completing save is
  `ITaskStore.CompleteRunIfFinishedAsync`, which saves inside its own lock transaction, and `TaskRun` raises no
  domain events.

## Approaches considered

- **A. New module "Notifications" (chosen)**, consuming a SharedKernel contract. Clean ownership; gets outbox,
  audit, soft delete and generated views for free. Cost: module scaffolding and a new repo.
- **B. Inside Settings.** Less scaffolding, but mixes messaging into the localization module.
- **C. In SharedKernel like tasks.** Rejected: one store is needed for every producer, and SharedKernel would own a
  schema and pages no host could opt out of.

The user chose **A, in its own repo like Settings**. Addressing: the user chose **user, scope subtree, or scope
subtree plus permission** over user-only (a producer often does not know who cares) and scope-only (would tell
viewers about records they cannot open).

## Design

### 1. The contract (SharedKernel)

**Kinds are declared, like permissions.** A producer defines each kind once, in its `.Application.Configurations`
next to its permissions and texts:

```csharp
public static class DeviceNotifications
{
    public static readonly NotificationKind Offline = NotificationKind.Create(
        "dm.device.offline",                 // name: <schema>.<root, kebab>.<event, kebab>
        DeviceTexts.OfflineTitle,            // TextDefinition, placeholders named: "{DeviceId} went offline"
        DeviceTexts.OfflineBody,             // optional TextDefinition
        NotificationImportance.Normal);      // default; a raise may override
}
```

The aggregate's feature configuration registers them (`builder.Notifications(DeviceNotifications.Offline)`), as it
does `builder.Permissions(...)`. `AddSerginCore` builds a `NotificationCatalog` from every module's configuration
source. Host start is refused for: a duplicate name, a name whose schema is not the module's (`sys` reserved for
SharedKernel), a kind whose texts are not in the text catalog, a placeholder in a text that the kind does not declare
(builder's call how arguments are declared, see "Left to the builder").

**Raising one.** The wire contract is one integration event,
`NotificationRaisedIntegrationEvent` (`[IntegrationEventName("sk.notifications.raised.v1")]`):

| Field | Meaning |
|---|---|
| `Kind` | the declared kind name |
| `Recipient` | `User(UserId)` or `Audience(ScopeId, PermissionName?)` |
| `Arguments` | placeholder values, each either `Data(string)` (user data, shown as stored) or `Text(key)` (a declared text, rendered in the reader's culture). An error is stored as its code plus description; the code's declared `ErrorText` is rendered when there is one, else the description |
| `Subject` | optional `(Schema, Root, Id)`: the record it is about, used for the link |
| `Href` | optional relative shell route, for a subject with no detail page (task runs) |
| `Importance` | `Normal` / `Important`; `Important` means banner and acknowledgement required |
| `ExpiresAtUtc` | optional |
| `Title`, `Body` | literal text, **only** for the authored kind `nt.message` (admin messages) |

A producer raises it the usual way: an `IIntegrationEventTranslator<TDomainEvent>` in its `.Application`
turns its domain event into a `NotificationRaisedIntegrationEvent`, so the row rides the producer's own save. For
code with no aggregate (task runs), SharedKernel exposes a small `INotificationOutbox.Raise(...)` that writes the
outbox row on a given `IOutboxDbContext` inside the caller's transaction. Both paths validate against the catalog
at raise time and throw on an undeclared kind (a programming error, caught in tests).

The producer decides **whether** and **whom** to notify. Notifications stores and shows; it never decides policy.

### 2. Task alerts: the first producer (SharedKernel)

SharedKernel declares four `sys` kinds — `sys.task.succeeded`, `sys.task.partly-failed`, `sys.task.failed`,
`sys.task.cancelled` — with texts in `TaskTexts`, all `Normal` (never a banner; decided), and the task store raises one inside the transaction that
completes the run (`CompleteRunIfFinishedAsync`), through `INotificationOutbox`. Host start refuses an
`ITasksDbContext` that is not an `IOutboxDbContext` (dm is both).

| Trigger | Succeeded | PartlyFailed | Failed | Cancelled |
|---|---|---|---|---|
| Manual, Run now, Once | notify | notify | notify | notify |
| Schedule (cron) | — | notify | notify | — |

Recipient: `User(run.ActingUserId)`. Skipped runs raise nothing. Subject: the root and target id for a one-record
run; `Href` to the Task runs page filtered to the run otherwise. Arguments: the task's label, the target label or
record count, the first error description.

### 3. Admin messages: the second producer (Notifications itself)

The authored kind `nt.message` is the only one whose title and body a person types.

> **Ruling (2026-11-26):** the kind is named `nt.message.sent`, not `nt.message`. A kind name is `<schema>.<resource>.<verb>` with at least three segments, and SharedKernel refuses a shorter one at start; every other mention of `nt.message` in this document means `nt.message.sent`.

- `SendMessageCommand(AudienceScopeId, Title, Body, Importance, ExpiresAtUtc?)` — requires
  `permission.nt.messages.send` **on the audience scope**, checked explicitly through `IScopeAuthorization` (the
  notification root is not `Scoped()`, so the type-derived check would pass on any scope). Title ≤ 200, body ≤ 4000,
  plain text. Recipient `Audience(AudienceScopeId, null)` (who that reaches: section 5). It writes the
  notification row directly (same module, no outbox hop).
- `RetractMessageCommand` (`IDeleteCommand`) — same permission on the audience scope; soft delete; no expected
  version. Retracting twice is not-found. A sent message is never edited: retract and resend.
- Admin pages (generated views, nav entry "Messages" under Administration › caption "Notifications"), gated on
  `permission.nt.messages.read`, list **only messages whose audience scope the caller's `Read` grants reach**
  (a North admin sees North's and its subtree's, a root admin all); detail and retract answer `Error.NotFound()`
  out of reach. Columns: scope, title, importance, sent by, sent at, expires, read and acknowledged counts.

### 4. Storage (Notifications module, schema `nt`)

| | |
|---|---|
| Repo | `poursh/Sergin.Administration.Notifications`, submodule at `src/Modules/Administration/Notifications/` |
| Projects | `Sergin.Administration.Notifications.*` (the eight `/add-module` projects + `.Presentation.Blazor`) |
| Schema / routes / texts / permissions | `nt`, `/nt/`, `notifications.*`, `permission.nt.*` |

- **`notification`** — aggregate root `Notification`, `Audited().SoftDeletable()`, **not** `Versioned()` (never
  edited after creation) and **not** `Scoped()` (its scope is the *audience*, not ownership). Columns: `id`, `kind`,
  `recipient_user_id` (nullable), `audience_scope_id` (nullable), `audience_scope_path ltree` (nullable),
  `required_permission` (nullable), `arguments jsonb`, `title`/`body` (nullable, `nt.message` only),
  `subject_schema`/`subject_root`/`subject_id` (nullable), `href` (nullable), `importance`, `raised_at_utc`,
  `expires_at_utc` (nullable), `source_event_id` (unique, nullable for direct writes: dedups at-least-once
  delivery), audit, soft delete. CHECK: exactly one of `recipient_user_id` / `audience_scope_id` is set.
- **`notification_receipt`** — `(notification_id, user_id)` PK, `read_at_utc`, `acknowledged_at_utc`. Written
  lazily when a user reads or acknowledges; nothing fans out on raise. One rule for every kind.
- The consumer is an `InboxIntegrationEventHandler<NotificationRaisedIntegrationEvent, …>`; the context implements
  `IOutboxDbContext`.
- Retention: a hosted purge deletes notifications older than `Sergin:Notifications:Retention`
  (default 90 days) (changed 2026-11-29: expired rows are kept until Retention so the admin list keeps them). Builder's call on the exact rule for unacknowledged important ones.
- Scope moves: `audience_scope_path` is rewritten after `sk.scopes.moved.v1` (extend `ScopePathRewriteHandler` to
  this column, or resolve paths at read time; builder's call).

### 5. Who sees what (read time)

**One audience rule for both forms** (decided): a user is in the audience of scope S when they hold a grant
**anywhere in S's subtree or above S** — for the permission form, a grant carrying that permission. So a North
message reaches a Feeder-1 operator (granted below), a North manager (granted at), and a root admin (granted above);
it never reaches a South-only user.

A notification is in a user's inbox when it is live, unexpired, its audience scope (if any) is live, and:

- `recipient_user_id` is the user — **no re-check against current grants** (decided: a one-user notification was
  addressed to that person on purpose); or
- `audience_scope_id` has no `required_permission`, and the audience rule holds for any active grant. With
  `IScopeDirectory.GetReachableAsync()` (each grant already expanded into its subtree): the audience scope is one of
  the reachable scopes (granted at or above) or an ancestor of one (granted below); or
- `audience_scope_id` has a `required_permission`, and the same rule holds over the scopes
  `IScopedPermissionChecker.GetReachAsync(userId, permission)` returns for that permission.

**Banner reach is narrower** (decided): an Important audience notification shows as a banner only to users granted
**at or below** the audience scope. A user who reaches it only from above (a root admin and a regional message) gets
it in the inbox, unread, with no banner and no acknowledgement asked. One-user Important notifications always banner.

**Deleted audience scope** (decided): when the audience scope is soft-deleted, its notifications leave every inbox.
The admin Messages page still lists them, marked "deleted scope", to anyone whose `Read` grant reached that scope
(in practice, holders above it).

The filtering happens **in SQL**, so paging and the unread count are correct: before the query, the handler asks the
existing `IScopedPermissionChecker.GetReachAsync(userId, permission)` (a cached `ScopeReach` per permission) for each
permission that appears among live audience notifications (a small set: declared kinds), and passes the scopes as
parameters. *My call.* A system identity has no inbox.

### 6. Reading and acting (any signed-in user, no permission)

- `GetMyInboxQuery(paging, unreadOnly, kind?)` — newest first, rendered in the reader's culture: the kind's declared
  texts with the stored arguments (or the literal title/body for `nt.message`).
- `GetMyNotificationSummaryQuery` — unread count + the oldest unacknowledged important notification (the banner).
- `MarkReadCommand(ids)`, `MarkAllReadCommand`, `AcknowledgeCommand(id)` — write the caller's receipts only; the
  handler re-checks the caller sees the notification.
- A kind no longer in the catalog (a module removed) renders a generic "Notification" text and stays readable.

**Link**: resolved at render time. `Subject` goes through the generated-view registry (root to detail route); `Href`
is used as given; neither means no link. The SharedKernel Application layer holds no view knowledge.

### 7. Live updates

- An in-process `INotificationSignal` (singleton, same shape as `IRunNotifier`, execution-context capture
  included). The consumer publishes after its save: to the user for a `User` recipient, as a **broadcast** for an
  audience recipient (every subscribed circuit reloads its summary — one count query — debounced like the activity
  indicator).
- Fallback poll of the summary every 60 s, so a multi-process deployment still converges.

### 8. UI

- **Bell** in the app bar next to the activity indicator, with an unread badge; opens a panel of the latest items
  (kind icon, title, relative time, unread dot), "Mark all read", "Open inbox".
- **Inbox page** `/nt/inbox`: paged, filter unread and kind; opening an item marks it read and follows its link. (Changed 2026-11-29: there is no inbox page or drawer entry, since a reader with no administrator permission saw an Inbox under Administration. The bell's modal is the whole inbox, paged 10, with the same filters.)
- **Banner**: an important, unacknowledged notification renders as a full-width `MudAlert` under the app bar on every
  page, with "Acknowledge". One at a time, oldest first. Not a modal.
- **Shell extension point**: SharedKernel gains a module-agnostic slot for app-bar components and one above `@Body`
  (e.g. `ISerginWebUiModule.AppBarComponents` / `PageBannerComponents`, rendered through `DynamicComponent`). Bell
  and banner live in the Notifications RCL; a host without the module shows neither.

```
┌──────────────────────────────────────────────────────────────────────┐
│ MeterMinder   [Scope: North ▾]   [Activity 1]   [🔔 3]   [fa ▾]  (U) │
├──────────────────────────────────────────────────────────────────────┤
│ ⚠ Maintenance tonight 22:00 — North Region          [Acknowledge]   │
├──────────────────────────────────────────────────────────────────────┤
│ Home > Device Management > Devices                                    │
```

### 9. Texts, tests, docs

- Every visible text declared; kind texts belong to their producer; `fa` rows added to the dev seed.
- Integration tests (host suite): the catalog's start refusals; raise through a translator and through
  `INotificationOutbox` lands in the same transaction (rollback leaves no row); redelivery dedup; each recipient form
  (user; scope subtree incl. ancestor, sibling-region leak, later joiner, revoked grant; scope + permission incl.
  holder without it, grant above, non-inheritable role); paging and count with mixed recipients; retract and expiry
  hide; receipts per user; banner order and acknowledge; the task alert table per trigger and outcome; the tasks-
  needs-outbox start guard; admin page reach; pseudo-locale sweep over the new routes. A test-only producer kind
  proves a module other than tasks and Notifications can raise one.
- `CLAUDE.md` in the new repo; root and SharedKernel `CLAUDE.md` gain the contract and the module.

## Decided by the user

- Producers: task alerts and admin messages first; the design is generic so any module and entity can notify.
- Addressing: one user, a scope subtree, or a scope subtree plus a required permission; later joiners included.
- Important notifications show as a banner that must be acknowledged; producers default to Normal, the task kinds
  are always Normal, an admin picks Important per message; a later joiner gets unexpired Important banners.
- One audience rule: a grant anywhere in the audience subtree or above it (with the permission, for that form).
  Banners only for users granted at or below the audience scope.
- One-user notifications are not re-checked against current grants.
- A deleted audience scope removes its notifications from inboxes; the admin page keeps them, marked.
- New module, own repo like Settings; Claude creates `poursh/Sergin.Administration.Notifications` with `gh` when the
  plan reaches that step (private by default; confirm visibility then).
- Admin Messages pages show only messages whose audience the caller's `Read` grants reach.
- Cron runs alert on Failed and PartlyFailed.
- Notifications are not versioned.

## My calls (not yet objected to)

- User-started runs alert on every outcome.
- Optional expiry; retract by soft delete; no editing after send.
- Read and acknowledge state in a per-user receipt, written lazily.
- Kinds declared and registered like permissions, with host-start refusals.
- One integration event as the wire contract; translator path for aggregates, `INotificationOutbox` for code without.
- Link resolved at render time from `Subject`, with `Href` as the escape hatch.
- Permission-audience filtering in SQL through the existing `IScopedPermissionChecker.GetReachAsync`.
- Arguments typed as data or declared text, so a task's label renders in the reader's language.
- Retention 90 days, configurable. Activity indicator unchanged.

## Left to the builder

- Exact table/column/index names; how `audience_scope_path` stays current after a move.
- How a kind declares its arguments (typed record vs. named list) and how placeholders are checked.
- The shell extension point's exact shape.
- Purge rule details for unacknowledged important notifications.
- Order of work across the three repos (SharedKernel PR first, then the new repo, then this host).
