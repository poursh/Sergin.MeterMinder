# Aggregate features

A platform behaviour for a whole aggregate is declared once, not coded in the domain type, the `DbContext` and every repository.

## How to declare

One class per aggregate root, in `.Application.Configurations`, in the root's folder:

```csharp
internal sealed class DeviceAggregateFeatureConfiguration : IAggregateFeatureConfiguration<Device>
{
    public void Configure(AggregateFeatureBuilder<Device> builder) =>
        builder.Audited().SoftDeletable().Scoped().Versioned();
}
```

The module's `DbContext` opts in with one override (copy it from `DeviceManagementDbContext`):

```csharp
protected override AggregateFeatureRegistry AggregateFeatures =>
    AggregateFeatureRegistry.FromAssemblies([DeviceManagementApplicationConfigurationsAssemblyReference.Assembly]);
```

- Child entities take the root's features. Exclude one with `builder.Audited(audit => audit.ExceptChild<Child>())`.
- Every feature you turn on needs a migration in the same PR.

## Current state

| Root | Audited | SoftDeletable | Scoped | Versioned |
|---|---|---|---|---|
| `Device` (dm) | yes | yes | yes | yes |
| `Manufacturer` (dm), with child `DeviceModel` | yes | yes | no | yes |
| `Role`, `Scope` (ua) | yes | yes | no | yes |
| `User` (ua) | no (permissions only) | no | no | no |
| `ConnectionProfile`, `DeviceModelProfile`, `DeviceProfile` (cn) | yes | yes | no | yes |
| `FirmwareObjectList` (cn), with its rows | yes | no (hard delete) | no | yes |

## Audit

- Four columns: `created_at_utc`, `created_by`, `modified_at_utc`, `modified_by`.
- `modified_*` stays `NULL` until the first update.
- The actor is the scope's `IUserContext`.
- Migration: add the columns nullable, backfill `created_*`, then make them `NOT NULL`.

## Soft delete

- Two columns: `deleted_at_utc`, `deleted_by`. A row is live when `deleted_at_utc IS NULL`. A CHECK keeps the two set together.
- A repository `Remove` becomes an UPDATE and cascades to children (`SoftDeleteInterceptor`).
- EF hides deleted rows with the named query filter `Sergin:SoftDelete`.
- **Raw SQL is not filtered.** Every query repository adds `deleted_at_utc IS NULL` for each soft-deletable table it reads.
- Unique indexes are partial over live rows, so a deleted key is free again.
- A soft delete fires no foreign key. If a `RESTRICT` protected a reference, add a validator rule instead (`DeleteManufacturerCommandValidator`).
- No restore or purge yet.
- Migration: add both columns nullable and the CHECK, then make the unique indexes partial.

## Scope

- Columns `scope_id` and `scope_path` (`ltree`). Set from the caller's current scope on insert. An update never changes them.
- EF filter `Sergin:Scope` shows only rows inside the current subtree that the caller's grants reach.
- **Raw SQL** adds `ScopeColumns.ReachSql` and calls `ScopeColumns.AddParameters`. Reference: `DeviceQueryRepository`.
- A record out of reach is `Error.NotFound()`.
- Uniqueness and in-use checks ignore the scope filter (`DeviceRepository.InEveryScope`).
- A scope move rewrites `scope_path` through the outbox (`sk.scopes.moved.v1`).
- Migration: add the columns nullable, backfill with the root scope, then `NOT NULL`.

## Row version

- `row_version uuid` on the root. Children have none. A change to a child still bumps the root's version.
- The version never appears on a command or response record. It travels in the scoped `ConcurrencyContext` (`Expected` in, `Current` out).
- Missing version: 428 (`VersionErrors.Required`). Wrong version: 412 (`VersionErrors.Stale`). Nothing is saved.
- `row_version` is also a normal EF concurrency token. Any update is checked against the version loaded in that scope, even without `Expected`.
- A GetOne handler derives from `VersionedQueryHandler<TQuery, TResponse>` and returns `Versioned<T>`.
- Blazor uses `ISerginDispatcher.SendVersionedAsync`. WebApi uses `If-Match` and `ETag`. gRPC uses interceptors.
- In tests, send a guarded command with `VersionedDispatch.SendAt…VersionAsync`.
- Migration: add the column nullable, backfill with `gen_random_uuid()`, then `NOT NULL`.

## Worked migration examples

Commit `de82bd7` holds the original migrations: `AddAuditColumns`, `AddSoftDeleteColumns`, `AddDeviceScope`, `AddRowVersionColumns`.

Designs: `docs/superpowers/specs/2026-09-23-aggregate-configuration-audit-design.md`, `2026-09-28-soft-delete-design.md`, `2026-10-17-scoped-aggregates-design.md`, `2026-09-29-optimistic-concurrency-design.md`.
