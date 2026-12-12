---
name: add-module
description: Scaffold a brand-new module in the Sergin modular monolith — eight projects (Domain, Application.Contracts, Application.Configurations, Application, Infrastructure, Infrastructure.Data, Presentation.WebApi, and the no-suffix composition root) plus an optional Presentation.Blazor RCL, their DbContext/schema/migrations wiring, solution-file entries, and host registration — following the existing UserAccess module as the template. Invoke with /add-module.
disable-model-invocation: false
---

Scaffold a new module for: $ARGUMENTS

Expected input: `<ModuleName> <SchemaName>`, e.g. `/add-module Billing bil`. Ask the user for whatever is missing — don't guess the module name or Postgres schema code. Schema codes in use so far: `dm` (DeviceManagement), `ua` (UserAccess), `st` (Settings) — pick something short and distinct.

Also ask whether the module needs a **Blazor UI surface**. A module can expose the Web API only (`ISerginWebApiModule`), the Blazor UI only (`ISerginWebUiModule`), or both — both existing modules do both. The UI parts of this skill (project 7 in step 1, the `ISerginWebUiModule` members in step 4, the UI host wiring in step 5) are optional and marked as such; skip them for an API-only module.

This is a much bigger, more error-prone scaffold than a single feature slice (see `/add-feature` for that). Use `src/Modules/Administration/UserAccess/**` as the reference implementation for every file below — read the matching file there before writing the new one, and match its style exactly (sealed/internal where UserAccess is sealed/internal, primary constructors, no comments). Do **not** add a first aggregate/feature as part of this skill — that's a separate `/add-feature` step once the module shell builds.

## 1. Create eight projects under `src/Modules/<Module>/` (nine with a UI)

The eight below are plain `Microsoft.NET.Sdk` (not `.Web`) class libraries — `Directory.Build.props` at the repo root already supplies `TargetFramework`, `Nullable`, analyzers, etc., so none of these csproj files need a `PropertyGroup`. Reference packages without a `Version` attribute; the version goes in the root `Directory.Packages.props` (NU1008 otherwise). (The optional ninth, `.Presentation.Blazor`, is `Microsoft.NET.Sdk.Razor` — see below.)

| Project | References | GlobalUsings.cs |
|---|---|---|
| `Sergin.<Module>.Domain` | `SharedKernel.Domain` | `global using ErrorOr;` / `global using Ardalis.GuardClauses;` |
| `Sergin.<Module>.Application.Contracts` | `SharedKernel.Application`, `<Module>.Domain` | `global using ErrorOr;` / `Sergin.SharedKernel.Domain` / `Sergin.SharedKernel.Application` — **not** `Sergin.<Module>.Domain` yet (see note below) |
| `Sergin.<Module>.Application.Configurations` | `<Module>.Application.Contracts` (only — `SharedKernel.Application` and `.Domain` arrive through it) | (none) |
| `Sergin.<Module>.Application` | `SharedKernel.Application`, `<Module>.Domain`, `<Module>.Application.Contracts`, `<Module>.Application.Configurations` (handlers check the `<Aggregate>Permissions` definitions) | same globals as `.Application.Contracts`, since handlers need the same domain/SharedKernel imports plus the request/response types `.Application.Contracts` now holds |
| `Sergin.<Module>.Infrastructure` | `SharedKernel.Infrastructure`, `<Module>.Application`, `<Module>.Infrastructure.Data` | `global using Dapper;` / `global using static Dapper.SqlMapper;` |
| `Sergin.<Module>.Infrastructure.Data` | `SharedKernel.Infrastructure.Data.EFCore`, `<Module>.Application`, `<Module>.Application.Configurations` | (none needed yet — add if EF namespaces get noisy) |
| `Sergin.<Module>.Presentation.WebApi` | `SharedKernel.Presentation.WebApi`, `<Module>.Application.Contracts` | `global using ErrorOr;` / `MediatR` / `Sergin.SharedKernel.Presentation` / `Sergin.SharedKernel.Presentation.WebApi` / `Sergin.SharedKernel.Presentation.WebApi.Endpoints` |
| `Sergin.<Module>` (composition root, no suffix) | `<Module>.Infrastructure`, `<Module>.Presentation.WebApi`, `<Module>.Application.Configurations`, `SharedKernel.Modules` (+ `<Module>.Presentation.Blazor` if the module has a UI) | (none) |

The composition root's csproj also needs:
```xml
<ItemGroup>
  <FrameworkReference Include="Microsoft.AspNetCore.App" />
</ItemGroup>
```
(copy `Sergin.Administration.UserAccess.csproj` verbatim as the template — its `ProjectReference`s + this `FrameworkReference`. Note it carries **five** `ProjectReference`s: `.Infrastructure`, `.Application.Configurations`, `.Presentation.WebApi`, `.Presentation.Blazor`, and `SharedKernel.Modules`. Drop the `.Presentation.Blazor` one for an API-only module; keep it otherwise, because `<Module>Module` needs the assembly-reference and navigation classes from it.)

**Optional 9th project — `Sergin.<Module>.Presentation.Blazor`** (skip for an API-only module). Copy `Sergin.Administration.UserAccess.Presentation.Blazor.csproj` verbatim; it is a Razor Class Library, not a plain class library:

```xml
<Project Sdk="Microsoft.NET.Sdk.Razor">
	<ItemGroup>
		<FrameworkReference Include="Microsoft.AspNetCore.App" />

		<PackageReference Include="MudBlazor" />
	</ItemGroup>

	<ItemGroup>
		<ProjectReference Include="..\..\..\SharedKernel\Sergin.SharedKernel.Modules\Sergin.SharedKernel.Modules.csproj" />
		<ProjectReference Include="..\..\..\SharedKernel\Sergin.SharedKernel.Presentation.Blazor\Sergin.SharedKernel.Presentation.Blazor.csproj" />
		<ProjectReference Include="..\Sergin.<Module>.Application.Configurations\Sergin.<Module>.Application.Configurations.csproj" />
		<ProjectReference Include="..\Sergin.<Module>.Application.Contracts\Sergin.<Module>.Application.Contracts.csproj" />
	</ItemGroup>
</Project>
```

It references the module's `.Application.Contracts` and `.Application.Configurations` (for the permission definitions its nav entries require) — never `.Application` directly, and never `.Infrastructure`. Pages reach handlers through MediatR only, and only need the request/response record shapes `.Application.Contracts` holds. It needs **two** import files, both copied from DeviceManagement, which is on the view split:
- `GlobalUsings.cs` — `global using ErrorOr;` / `MediatR` / `Sergin.SharedKernel.Application` / `Sergin.SharedKernel.Application.Commands.Queries` / `Sergin.SharedKernel.Presentation.Blazor.{Dispatching,Navigation,Validation,Views}`, plus one line per feature namespace (covers the `.razor.cs` code-behind).
- `_Imports.razor` — `Microsoft.AspNetCore.Components{,.Forms,.Routing,.Web}`, `MudBlazor`, `Sergin.SharedKernel.Application`, `Sergin.SharedKernel.Application.Securities.Authorization`, `Sergin.SharedKernel.Presentation.Blazor.{Dispatching,Errors,Navigation,Pages,Views}`, plus one line per feature namespace as pages get added, and one per `<Aggregate>[/<ChildEntity>]/Components/` namespace once a non-routable component exists (covers the markup). Layout per aggregate is `<Aggregate>/{Models,Pages,Components}/`, with a child entity nested as `<Aggregate>/<ChildEntity>/{Models,Pages,Components}/` — see `/add-feature`.

No `InternalsVisibleTo` here — unlike endpoints and repositories, the Blazor types are `public` (the host reflects over them to route).

The RCL's pages are generated: per aggregate it holds an `<Aggregate>ViewConfiguration : IAggregateViewConfiguration<TRoot>` (required; empty when the command types imply everything) and thin routable pages (`@page` with the `/{schema}/` prefix, `@layout SerginPageLayout`, one `SerginGeneratedListView`/`DetailView`/`FormView<TRoot>`), not hand-written views; see `/add-feature` and UserAccess's `Users/`, `Roles/` and `Scopes/` configurations.

Two small files complete the shell, both copied from `Sergin.Administration.UserAccess.Presentation.Blazor/`:
- `<Module>BlazorAssemblyReference.cs` — `public static class <Module>BlazorAssemblyReference { public static readonly Assembly Assembly = typeof(<Module>BlazorAssemblyReference).Assembly; }`. This is what `UiAssembly` returns; **note it is a separate type from `<Module>ApplicationAssemblyReference`** and the two must not be conflated — `ApplicationAssembly` is deliberately UI-free.
- `<Module>Navigation.cs` — `public static class <Module>Navigation { public static SerginNavGroup Group { get; } = new(<Module>Texts.MenuTitle, Icons.Material.Filled.<Icon>, Order: <n>); public static IReadOnlyCollection<SerginNavItem> Items { get; } = [ ... ]; }`. `Group` is the drawer group the module's entries sit under and the module step of every breadcrumb trail; its `Order` sorts groups across modules with ties broken by title — Device Management uses 100 and the shared Administration group 200, so leave gaps. **A module that belongs under Administration does not declare a group of its own**: `Group` returns `SerginNavGroups.Administration` (`Sergin.SharedKernel.Presentation.Blazor.Modules`), as `UserAccessNavigation` and `SettingsNavigation` do (`public static SerginNavGroup Group => SerginNavGroups.Administration;`), and the catalog merges every module returning an equal group into one drawer section; give it entry `Order`s that do not collide with Users 200, Scopes 210 and Languages 300. Only a module with its own area declares a group, and then it needs the `MenuTitle` text below. Start `Items` empty (`[]`); `/add-feature` adds an entry per list page (a group with no visible entry is not rendered). A `SerginNavItem` is `(TextDefinition Label, string Href, string Icon, int Order = 0, PermissionDefinition? RequiredPermission = null)` — the label is a declared text (the aggregate's `Title`), never a string, and `SerginNavGroup` takes `(TextDefinition Title, string Icon, int Order)`: `Href` must be the schema-prefixed absolute path (`"/bil/invoices"`), `Icon` is a raw string so the contract stays UI-library-free (existing modules pass MudBlazor `Icons.Material.Filled.*` constants), and `Order` sorts within the module's group, ties broken by `Label`.

**Note on the empty `Domain` project**: a C# namespace only exists once some type declares it, and this skill deliberately creates `Sergin.<Module>.Domain` with zero classes. Don't add `global using Sergin.<Module>.Domain;` to the Application project's `GlobalUsings.cs` yet — it won't compile — add that line as part of the first `/add-feature` invocation, once an aggregate under that namespace actually exists.

**`InternalsVisibleTo` — three places, not one.** `<Module>DbContext`, repositories, and endpoints are all `internal`, instantiated only from the composition root, so each of `.Infrastructure`, `.Infrastructure.Data`, and `.Presentation.WebApi` needs a `Properties/AssemblyInfo.cs` granting `[assembly: InternalsVisibleTo("Sergin.<Module>")]` (copy the UserAccess ones verbatim, swap the module name).

## 1b. The module's texts

Nothing the module shows is a string literal (`docs/architecture/localization.md`). Its text keys start with the module's **full name in kebab case** — `Billing` → `billing`, `DeviceManagement` → `device-management` — which is `ISerginModule.Name` (step 4); the catalog refuses a key outside that segment, and two modules with one name fail host start.

- `Sergin.<Module>.Presentation.Blazor/<Module>UiTexts.cs` (RCL root) — the texts that belong to no aggregate, starting with the drawer group's title, which only the UI shows: `public static class <Module>UiTexts { public static readonly TextCategory Category = TextCategory.Create("<Module>"); public static readonly TextDefinition MenuTitle = Category.Text("MenuTitle", "<Module display name>"); }`. `DeviceManagementUiTexts` is the reference; a module under Administration has no `<Module>UiTexts` at all, since the shared group's title is SharedKernel's `ShellTexts.Navigation.AdministrationGroup`. A module with no RCL declares no menu title.
- Each aggregate later gets its own `<Aggregate>Texts` beside its feature configuration (fields, `Singular`, error texts) and an `<Aggregate>UiTexts` in the RCL for its pages' texts, which calls `builder.Texts(<Aggregate>Texts.Category).Named(<Aggregate>Texts.Singular)`; every configured request's shown properties need a `FieldText` there and the rest `NotShown(...)`, or the field-text guard refuses the host — `/add-feature` covers it.
- Nothing to register: `AddSerginCore` scans the module's `ConfigurationsAssembly` for public static text classes.
- A domain error key the module raises (`ErrorText.Of(...)`) is a `const string` in `.Domain/<Aggregate>/<Aggregate>ErrorKeys.cs`, declared again in the texts class; copy `DeviceManagementTextTests.EveryDomainErrorKey_IsDeclared` into a `Localization/<Module>TextTests.cs` with the module's first error key.

## 2. Application-layer plumbing (composition root of DI/MediatR)

In `Sergin.<Module>.Application/`:
- `<Module>AssemblyReference.cs` — note the actual class name is **`<Module>ApplicationAssemblyReference`** (matches `UserAccessApplicationAssemblyReference`, not just `UserAccessAssemblyReference`), wrapping `typeof(...).Assembly` for MediatR scanning.
- `I<Module>UnitOfWork.cs` — `public interface I<Module>UnitOfWork : IUnitOfWork;` (from `Sergin.SharedKernel.Application`).

In `Sergin.<Module>.Application.Contracts/`:
- `<Module>ApplicationContractsAssemblyReference.cs` — `public static class <Module>ApplicationContractsAssemblyReference { public static readonly Assembly Assembly = typeof(<Module>ApplicationContractsAssemblyReference).Assembly; }`, wrapping `typeof(...).Assembly` for `ISerginModule.ContractsAssembly`. **Note this is a third, separate assembly-reference type from both `<Module>ApplicationAssemblyReference` and `<Module>BlazorAssemblyReference`** — don't conflate any of the three.

In `Sergin.<Module>.Application.Configurations/`:
- `<Module>ApplicationConfigurationsAssemblyReference.cs` — same shape again (`public static class <Module>ApplicationConfigurationsAssemblyReference { public static readonly Assembly Assembly = typeof(<Module>ApplicationConfigurationsAssemblyReference).Assembly; }`), for `ISerginModule.ConfigurationsAssembly` and, once the module configures an aggregate, the `DbContext`'s `AggregateFeatures` override. This project holds every `<Record>Configuration` and `<Root>AggregateFeatureConfiguration` the module will declare, in folders mirroring the record's or root's own; `AddSerginCore` reads both registries from it and refuses a configuration in `.Application` or `.Application.Contracts`. A fresh module has none, so the project starts with the marker alone.

## 3. Infrastructure.Data: DbContext, design-time factory, schema

In `Sergin.<Module>.Infrastructure.Data/`:
- `<Module>DbContext.cs` — mirror `UserAccessDbContext.cs`:
  ```csharp
  public interface I<Module>DbContext : IDbContext;

  internal sealed class <Module>DbContext(DbContextOptions<<Module>DbContext> options)
      : SerginDbContext(options), I<Module>DbContext, I<Module>UnitOfWork
  {
      public const string Schema = "<schema>";

      protected override AggregateFeatureRegistry AggregateFeatures =>
          AggregateFeatureRegistry.FromAssemblies([<Module>ApplicationConfigurationsAssemblyReference.Assembly]);

      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
          modelBuilder.HasDefaultSchema(Schema);
          modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);
          base.OnModelCreating(modelBuilder);
      }
  }
  ```
  Keep the `AggregateFeatures` override from the start: without it, the first `<Root>AggregateFeatureConfiguration` the module adds is never applied to the EF model, and the startup guard refuses the host. A module with a `Scoped()` aggregate also adds `modelBuilder.HasPostgresExtension("ltree");`, as `UserAccessDbContext` does.
- **Outbox (optional).** To publish or consume integration events, also implement `IOutboxDbContext` (`Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox`): add `public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();`, `public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();` and `modelBuilder.ApplyOutbox();` after `ApplyConfigurationsFromAssembly`, then a migration for the two tables (nullable-free, they are new tables). `AddModuleDbContext` sees the interface and registers the module's inbox and relay source. Both existing modules opt in. Scope path rewrites after a scope move do not need it: `AddModuleDbContext` registers `ScopePathRewriteHandler<TContext>` for every context.
- `<Module>DbContextDesignTimeFactory.cs` — copy `UserAccessDbContextDesignTimeFactory.cs`, swapping the type name and schema. This is what lets `dotnet ef migrations add` run against `appsettings.Development.json` without the host project.
- No `IEntityTypeConfiguration` / migration yet — those come from the first `/add-feature` slice, once there's an aggregate to map. An empty DbContext with no entities is fine as the initial scaffold; add no migration until a feature adds a table (or until you opt into the outbox).

## 4. Composition root: `Sergin.<Module>/<Module>Module.cs`

Create `Sergin.<Module>/<Module>Module.cs` — copy `Sergin.Administration.UserAccess/UserAccessModule.cs` exactly, renaming `UserAccess` → `<Module>` and swapping the schema/DbContext/assembly-reference types:

- `public sealed class <Module>Module : ISerginWebApiModule, ISerginWebUiModule` (both from `Sergin.SharedKernel.Modules`; drop `ISerginWebUiModule` for an API-only module). Both interfaces extend the core `ISerginModule` — **one class per module implements every capability the module exposes**, and each host picks the ones it cares about.
- `Name` → `"<Module>"` (the first segment of the module's text keys, kebab-cased; see step 1b). `Schema` → `<Module>DbContext.Schema`; `ApplicationAssembly` → `<Module>ApplicationAssemblyReference.Assembly`; `ContractsAssembly` → `<Module>ApplicationContractsAssemblyReference.Assembly`; `ConfigurationsAssembly` → `<Module>ApplicationConfigurationsAssemblyReference.Assembly`.
- `AddServices` → `services.AddModuleDbContext<<Module>DbContext, I<Module>DbContext, I<Module>UnitOfWork>(configuration, <Module>DbContext.Schema);` plus per-aggregate `Add<X>Dependencies()` calls (none yet on a fresh module).
- `MigrateAsync` → `services.MigrateDbContextAsync<<Module>DbContext>();`
- `MapEndpoints` → per-aggregate `Map<X>Endpoints()` calls (empty method body on a fresh module). *(`ISerginWebApiModule`)*
- `UiAssembly` → `<Module>BlazorAssemblyReference.Assembly` — the Blazor RCL, **never `ApplicationAssembly`**, which is deliberately UI-free. *(`ISerginWebUiModule`)*
- `NavGroup` → `<Module>Navigation.Group`. *(`ISerginWebUiModule`)*
- `NavItems` → `<Module>Navigation.Items`. *(`ISerginWebUiModule`)*

Don't add an aggregate-specific `<Aggregate>InstallationExtensions.cs` (like `UserInstallationExtensions.cs`) as part of this skill — that's created by the first `/add-feature` invocation for this module.

## 5. Wire into the host

There is only **one** host — `src/Hosts/Sergin.MeterMinder.Hosts.All/`, the Blazor Server UI. (The Web API host was dropped; see the repo `CLAUDE.md`. Implement `ISerginWebApiModule` on the module class anyway — nothing calls `MapEndpoints` today, but keeping the capability whole is what makes re-adding an API host a ~20-line `Program.cs`.)

- `Program.cs` — add `using Sergin.<Module>;` and one element to the modules collection: `IReadOnlyCollection<ISerginModule> modules = [new DeviceManagementModule(), new UserAccessModule(), new SettingsModule(), new <Module>Module()];` — nothing else. `AddSerginBlazorApp`/`UseSerginWebUiAsync<App>` pick up the new `ISerginWebUiModule` automatically: its `UiAssembly` joins `AddAdditionalAssemblies`, its `NavItems` join the shared nav menu, its texts join the catalog (and so the Platform translation pages), and the bootstrap loops handle MediatR, DI, and migrations.
- csproj — add `<ProjectReference Include="..\..\Modules\<Module>\Sergin.<Module>\Sergin.<Module>.csproj" />`. If the module has a UI, add a **second** reference to `Sergin.<Module>.Presentation.Blazor` directly. The second looks redundant and is not. Static web assets (`_content/...`) propagate only through projects importing `Microsoft.NET.Sdk.StaticWebAssets`; the composition root is a plain `Microsoft.NET.Sdk`, so the chain host → composition root → RCL breaks silently at the middle hop (`ResolveReferencedProjectsStaticWebAssetsConfiguration` probes with `SkipNonexistentTargets="true"`, so nothing warns — the CSS just 404s at runtime and the UI renders unstyled). The existing csproj carries a comment saying exactly this; add the new reference next to it.
- Nothing to change for sign-in. In `DevUser` mode (the `dotnet run` default) every request runs as `Sergin:DevUser`, seeded as `administrator` at the root, so it passes every check. In `Keycloak` mode (Docker Compose) a user holds only what UserAccess grants them. The seeded `administrator` role holds `permission.sys.platform-all`, which covers the new module's permissions too. The seeded `viewer` role, which every new external user gets, holds an explicit list (seeded by UserAccess's `InitialCreate`), so the new module's read permission reaches viewers only if a new UserAccess migration adds the role-permission row or an administrator grants it on a role page. The module defines its permissions per aggregate as `<Aggregate>Permissions` classes of `PermissionDefinition`s in `.Application.Configurations` (which `.Application` and `.Presentation.Blazor` reference for them) and registers them with `builder.Permissions(...)` in each root's `AggregateFeatureConfiguration`; a configuration or nav entry that names an unregistered definition fails host start.

Route templates in the new module's pages must start with `/<schema>/` — a startup guard in `UseSerginWebUiAsync` reflects over every module's `UiAssembly` and throws, naming any component whose `@page` doesn't. Razor `@page` templates are compile-time constants, so there is no `MapGroup(schema)` equivalent to prefix them centrally the way minimal-API endpoints are prefixed.

## 6. Register in `Sergin.MeterMinder.slnx`

Add a new `<Folder Name="/src/Modules/<Module>/">` (mirroring the DeviceManagement/UserAccess folders) listing the non-Presentation projects (Domain, Application.Contracts, Application.Configurations directly after Contracts, Application, Infrastructure, Infrastructure.Data, and the composition root), plus a `<Folder Name="/src/Modules/<Module>/Presentation/">` for the presentation projects — both `.Presentation.WebApi` and (if present) `.Presentation.Blazor`. That split (presentation projects sit in their own subfolder) matches both existing modules.

## After scaffolding

1. Build to confirm the empty module compiles and wires up cleanly — this repo treats every analyzer/style warning as a build error:
   ```
   dotnet build Sergin.MeterMinder.slnx
   ```
2. Run `dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.All` (http://localhost:5002) and confirm startup doesn't throw — an empty `NavItems` and a page-less `UiAssembly` are both fine at this stage; what this proves is that the duplicate-schema and duplicate-name guards, the route-prefix guard, the text catalog's key checks, the field-text guard and `Sergin:DevUser` validation all pass.
3. Hand off to `/add-feature <Module> <Aggregate> <Feature> command` for the module's first vertical slice — that step is what actually creates the aggregate, the `IEntityTypeConfiguration`, the first EF migration, and (optionally) the module's first pages and nav entry.
