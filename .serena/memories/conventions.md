# Conventions

## Style

- File-scoped namespaces, usings outside the namespace, 4 spaces, CRLF.
- `var` only when the type is apparent; explicit type for built-in types and elsewhere.
- `dotnet ef migrations add` writes a block-scoped namespace (IDE0161 error): convert the migration `.cs`; leave `.Designer.cs` and the snapshot.

## Domain and application

- New ids: `Guid.CreateVersion7()`, never `Guid.NewGuid()`.
- Aggregates: private constructor, `static Create(...)`, no public setters, named behaviours. Value objects are sealed records implementing `IValueObject`; length limits are `const int MaxLength` on them.
- Child entities are created and written only through the root; no child write repository.
- Slice folder: `<Aggregate>[/<Child>]/Commands/<Feature>/`. Queries also live under `Commands/`; there is no `Queries/` folder.
- Every write command has a FluentValidation validator next to its handler. Handlers are `internal sealed`.
- Command and aggregate configurations live only in `.Application.Configurations`; host start refuses them elsewhere.
- Presentation projects reference `.Application.Contracts`, never `.Application` or `.Infrastructure`.
- Policy (permissions, expected version) is opt-in per slice. A command without a configuration is not a bug.

## Data

- Raw SQL on a soft-deletable table adds `deleted_at_utc IS NULL`; on a scoped table adds `ScopeColumns.ReachSql`.
- `IUniqueKeyRepository<TKey>` is advisory: the unique index ships in the same PR.
- Turning on `Audited`, `SoftDeletable`, `Scoped`, `Versioned` or tasks ships its migration in the same PR.

## Blazor

- Inject `ISerginDispatcher`; never `ISender` or `IMediator`.
- `.razor` is markup only; C# goes in `.razor.cs`. No `@code`.
- Page routes start with `/{schema}/`; checked at host start.
- Visible text is declared as `TextDefinition` or `FieldText`, never a string label. Renaming a text key or permission orphans stored translations or grants.
- Panel-like blocks are `MudPaper`, not a styled `div`.

Reference slice to copy: UserAccess `Users/`. Reference for views and aggregate features: DeviceManagement `Devices/`.
