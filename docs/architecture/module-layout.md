# Module layout

Reference implementation: `src/Modules/Administration/UserAccess/**/Users/**`.
When unsure about a shape, read the matching file there first.

## Projects in a module

Arrows show references. Dependencies point inward.

| Project | Holds | References |
|---|---|---|
| `.Domain` | Aggregates, entities, value objects, repository interfaces | SharedKernel.Domain |
| `.Application.Contracts` | Request and response records only | SharedKernel.Application, `.Domain` |
| `.Application.Configurations` | Command configurations, aggregate feature configurations, `<Aggregate>Permissions`, `<Aggregate>Texts` | `.Application.Contracts` |
| `.Application` | Handlers, validators, `IUnitOfWork`, query repository interfaces | Contracts, Configurations |
| `.Infrastructure` | EF write repositories, raw-SQL query repositories | |
| `.Infrastructure.Data` | `DbContext`, EF configurations, converters, migrations | |
| `.Presentation.WebApi` | Minimal-API endpoints (`IEndpoint`) | Contracts only |
| `.Presentation.Blazor` | Razor Class Library: pages, views, components, `<Aggregate>UiTexts` | Contracts, Configurations |
| `Sergin.<Module>` (no suffix) | Composition root: the `<Module>Module` class | all of the above |

DeviceCommunication has one more kind: `Integrations/Sergin.MeterMinder.DeviceCommunication.Integrations.<Name>`, one per manufacturer or national standard.
It holds that integration's device standards, texts and listener. It references `.Domain` and `.Application.Configurations`, and `.Infrastructure` when it has a listener.
Only the composition root, a host or a test references an integration. No integration references another. `DeviceCommunicationIntegrationsTests` checks this.

Rules:

- Presentation projects reference `.Application.Contracts`, never `.Application` or `.Infrastructure`.
- `ApplicationAssembly` is the handler project. MediatR scans only it. Never return it as `UiAssembly`.
- Command and aggregate configurations go only in `.Application.Configurations`. Host start refuses one found in Contracts or Application.
- Each of Contracts and Configurations has an `...AssemblyReference` marker class for the module to return.

## The module class

`<Module>Module` implements `ISerginModule` plus `ISerginWebApiModule` and `ISerginWebUiModule`.

- `ISerginModule`: `Schema`, `ApplicationAssembly`, `ContractsAssembly`, `ConfigurationsAssembly`, `AddServices`, `MigrateAsync`.
- `ISerginWebApiModule`: `MapEndpoints`.
- `ISerginWebUiModule`: `UiAssembly`, `NavGroup`, `NavItems`, `NavCaption`.

Implement all three even though no host maps endpoints today.

## Navigation

- The drawer groups entries by `SerginNavGroup`, not by module.
- DeviceManagement has its own group (Order 100). UserAccess, Settings and Notifications share `SerginNavGroups.Administration` (Order 200).
- Inside a shared group each module's entries sit under its `NavCaption`. The caption shows only when two or more modules in the group have visible entries.
- A new administration module returns `SerginNavGroups.Administration`. Do not declare a new group.
- Do not expose the caption text a second time through `<Module>Navigation`. The text scan refuses a duplicate key.

## Domain

- Build an aggregate with a private parameterless constructor and a `static Create(...)` factory. `Create` uses object-initializer syntax: `new User { Id = ..., UserName = userName, IsActive = true }`.
- No public setters. Change state through named methods (`User.Deactivate()`).
- Ids and value objects are `sealed record`s in the same file as their aggregate.
- Every value object implements `IValueObject`. A single-value wrapper implements `IValueObject<TValue>`: `public sealed record UserInternalId(Guid Value) : IValueObject<Guid>;`. `ValueObjectGuardTests` checks this.
- A length limit is `const int MaxLength` on the value object. Validators and EF read it.
- A repository interface extends `IRepository<TRoot, TId>`. Each alternate key adds `IUniqueKeyRepository<TKey>` and a unique index in the same PR.

### Child entities

- Derive from `Entity<TId>`. Put it in a folder under its root: `Domain/Manufacturers/DeviceModels/DeviceModel.cs`. Never a top-level sibling folder.
- `internal static Create`, called only by the root. The root adds it through a behaviour (`Manufacturer.AddModel`) that returns `ErrorOr<TEntity>` and holds the collection's rules.
- No write repository for a child. Writes go through the root's repository. A read-side query repository is fine.
- If something outside the aggregate holds a foreign key to the child, map it with `HasMany(...).WithOne()` and `Navigation(...).HasField(...)`, not `OwnsMany`.
- Mirror the nested folder in every project. Feature folders use the aggregate words: `DeviceModels/Commands/Add/AddDeviceModelCommand.cs`.

## Application

- Feature folder: `<Aggregate>[/<Child>]/Commands/<Feature>/`. Queries live under `Commands/` too. Do not create a `Queries/` folder.
- Request and response records live in Contracts. Handler, validator and query repository interface live in Application.
- Handlers are `internal sealed class`.

## Infrastructure

- Write repositories derive from `EfRepository<TRoot, TId>`. Add only the named lookups and `IsTakenAsync` on top:

  ```csharp
  public Task<bool> IsTakenAsync(DeviceId key, CancellationToken cancellationToken = default)
      => AnyAsync(d => d.DeviceId == key, cancellationToken);
  ```

- Named lookups use `Set.SingleOrDefaultAsync(...)` and go on the repository interface.
- Query repositories use raw SQL through `IDbConnectionFactory` (Dapper):
  - Open one connection per method: `using DbConnection connection = await connectionFactory.CreateConnectionAsync();`
  - SQL is a `"""..."""` literal. Alias snake_case columns to the record's property names: `SELECT user_name AS userName`.
  - A list query sends two statements in one `QueryMultipleAsync`: the count, then the page. Wrap as `new ListQueryResponse<TItem>(list, count)`.
  - Materialize as `IReadOnlyCollection<TItem> list = [.. await res.ReadAsync<TItem>()];`.
  - Not found is bare `Error.NotFound()`.
- Register one class that implements several query interfaces once per interface.

## Infrastructure.Data

- One `DbContext` per module, own schema (`HasDefaultSchema`), own migrations history table, snake_case naming.
- Value converter for a wrapped value object:

  ```csharp
  internal sealed class FooConverter : ValueConverter<Foo, TPrimitive>
  {
      private static readonly ConverterMappingHints defaultHints = new();
      public FooConverter() : this(null) { }
      public FooConverter(ConverterMappingHints? mappingHints)
          : base(x => x.Value, x => new Foo(x), defaultHints.With(mappingHints)) { }
  }
  ```

  For a nullable one, see `ManufacturerAddressConverter`.

## Migrations

```bash
dotnet ef migrations add <Name> \
  --project src/Modules/<Module>/<...>.Infrastructure.Data \
  --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All
```

- Convert the new file to a file-scoped namespace before building (IDE0161).
- Migrations apply at start in Development only.
- The design-time factory reads `Sergin:ConnectionStrings:Database` from `appsettings.Development.json` only. `migrations add` works without it. `database update` does not.
- Every module starts from `InitialCreate`. Read it for the converted shape.

## Naming

| Thing | Name |
|---|---|
| Command response | `<Feature>CommandResponse` |
| Single-item query | `Get<Aggregate>ByIdQueryCommand` returning `<Aggregate>QueryResponse` |
| List query | `Get<Aggregate>ListQueryCommand` returning `Get<Aggregate>ListItem` items |
| Contracts records | `sealed record`, typed ids, `RootId` for a child's parent |
| WebApi request DTO | plain `record` (`NewUserModel`) |
| Endpoint class | `internal class`, never sealed |

- A local variable takes the narrowest interface it needs (`IReadOnlyCollection<T>`, not `List<T>`).
- Check the project's `GlobalUsings.cs` and, in Blazor, `_Imports.razor` before you add a `using`.

## WebApi endpoints

- Implement `IEndpoint`. Map them in `<Aggregate>InstallationExtensions.Map<Aggregate>Endpoints`.
- Routes have no schema segment (`/users`). The host adds it.
- Call `.ToApiResult()` on the `ErrorOr` result.
- Inject `ISender` directly.
- `.Produces<T>()` is on Create and GetList endpoints, not GetOne. Follow the family you extend.
