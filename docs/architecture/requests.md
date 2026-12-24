# Requests: commands, queries, policy, validation

## Flow

- **Write**: command, handler, aggregate method, EF repository, `IUnitOfWork.SaveChangesAsync`.
- **Read**: query, handler, query repository (raw SQL). `null` becomes `Error.NotFound()`.
- Handlers return `ErrorOr<T>`.

## Pipeline behaviors

Registered in `AddSerginCore`, in this order:

1. `TaskCommandGuardBehavior`: refuses a task sent inline (`Tasks.MustRunAsTask`).
2. `PermissionCheckPipelineBehavior`: checks the permissions the request's configuration requires.
3. `ExpectedVersionPipelineBehavior`: refuses a missing version (428) or a stale one (412).
4. `UniqueKeyConflictPipelineBehavior`: a save that hits a unique index answers a Conflict (`General.UniqueKeyTaken`).
5. `ValidationPipelineBehavior`: runs the request's FluentValidation validator.

These run for requests only, not for domain-event handlers.

## Command types

Every request record implements an effect interface from `Sergin.SharedKernel.Application.Commands.Types`.
The interface names the aggregate and what the request does. Reference:

```csharp
public sealed record UpdateDeviceCommand(DeviceIntenralId Id, DeviceId DeviceId, DeviceModelInternalId DeviceModelId)
    : ICommand<UpdateDeviceCommandResponse>, IUpdateCommand<Device, DeviceIntenralId>;
```

- Commands: `ICreateCommand`, `IUpdateCommand`, `ISetPropertyCommand`, `ITransitionCommand`, `IMoveCommand`, `IDeleteCommand`, `IAddChildCommand`, `IRemoveChildCommand`, `IAddValueCommand`, `IRemoveValueCommand`, `ISystemCommand`.
- Queries: `IGetOneQuery`, `IAuditQuery`, `IListOf<TRoot>`, `IChildListOf`, `ITreeQuery`, `IOverviewQuery`, `IEntityOverviewQuery`, `IEntityViewQuery`, `IChildGetOneQuery`.
- Targets: `IEntityTarget` (`Id`), `IChildEntityTarget` (`RootId`, `Id`), `IRootTarget` (`RootId`), `ICollectionTarget<TRoot>`, `IUnderParent` (`ParentId`).
- `ISelectable` marks a command that may run once per selected row.
- A create response implements `ICreatedResponse` (`Guid Id`).
- Host start refuses a wrong shape and names the type.

## Configuration

Policy goes in `internal sealed class <Record>Configuration : ICommandConfiguration<<Record>>` in `.Application.Configurations`, in the folder that mirrors the record's.

```csharp
builder.RequirePermissions(DevicePermissions.Delete);
```

- Policy is opt-in. Most commands have no configuration.
- A typed record without a configuration still gets what its type implies: root, scope, version rule. It requires no permission.
- `ProvisionExternalUserCommand` has no configuration on purpose.

## Permissions

- A permission is a `PermissionDefinition`, never a string. Define each one once in `public static class <Aggregate>Permissions` in `.Application.Configurations/<Aggregate>/`.
- Name format: `permission.<schema>.<resource>.<action>`. `sys` is reserved for SharedKernel.
- Register them in the aggregate's feature configuration: `builder.Permissions(...)`.
- Host start refuses: one name in two places, a wrong schema, a required or nav permission that is not registered.

### Which scope a check uses

- The root's features decide. `Device` is `Scoped()`: its requests are checked on the caller's current scope.
- `Manufacturer` and `User` are not scoped: the caller passes with the permission on any scope.
- An untyped request is checked on the current scope.
- The save checks again on each written record's scope (`RecordScopeInterceptor`).
- A configuration cannot choose the scope.

## Expected version

- A command that targets an existing entity, child or child collection of a `Versioned()` root requires a version. Create commands and queries never do.
- `builder.WithoutExpectedVersion()` opts out (`MoveScope`, `DeleteScope`). The registry refuses it where no version would be required.
- `Commands/Types/MigrationPinTests` pins the forty-four guarded commands.
- Mechanics: [aggregate-features.md](aggregate-features.md#row-version).

## Validation

- Every write command has a validator: `internal sealed class <Feature>CommandValidator : AbstractValidator<<Feature>Command>`, next to its handler. Exception: `ReadDeviceProfileCommand` (target id only).
- `AddSerginCore` finds validators by scanning `ApplicationAssembly`. Nothing to register.
- A shape rule targets `.Value` and calls `.OverridePropertyName(nameof(Command.Property))`. That name becomes `Error.Code`.
- Repository rules target the wrapper, not `.Value`, and run only when the shape rule passed:

  ```csharp
  RuleFor(x => x.DeviceId).MustBeUniqueIn(devices).When(x => /* shape passed */);
  RuleFor(x => x.ManufacturerId).MustExistIn(manufacturers, ManufacturerTexts.Singular);
  RuleFor(x => x.DeviceModelId).MustExistIn(manufacturers.ModelExistsAsync, DeviceModelTexts.Singular);
  ```

- Validators take repositories through the constructor.
- Repository rules are advisory. The unique index is the guarantee: a duplicate that slips past the validator ends as a Conflict (`General.UniqueKeyTaken`).
- A rule inside one aggregate belongs to the aggregate, not the validator. `Manufacturer.AddModel` refuses a duplicate name itself.
- `ProvisionExternalUserCommandValidator` has no uniqueness rule on purpose: it links an existing user.
- List queries have validators too (`ListQueryValidator<TQuery>`). Other queries have none.

## List queries

- Each list feature has its own record: `public sealed record GetDeviceListQueryCommand : ListQuery<GetDeviceListItem>`. The `ListQuery` types are abstract, so this is required.
- Declare an explicit constructor that calls `base(paggination, term, filtering, sorting)`.
- Fields are declared once as a `ListFieldSet` in Contracts (`DeviceListFields`). The validator refuses any other sort or filter.
- The query repository maps field ids to SQL in a static `ListQueryColumns` and calls `ListQuerySql.Apply`. Values are always parameters.
- `PageIndex` is 1-based.

## Errors

- Not found is bare `Error.NotFound()`.
- A domain error a person sees carries its text key: `Error.Validation(nameof(X.Name), "<English>", ErrorText.Of(<Aggregate>ErrorKeys.NameInUse))`.
- Do not translate Postgres error codes in one handler. That is a separate cross-cutting change.
- One exception: a handler that expects one particular duplicate may catch `UniqueKeyConflictException` with a filter on its `ConstraintName`, to answer the error its validator gives (`SetGatewayAddressCommandHandler`). Any other duplicate stays with the pipeline.
