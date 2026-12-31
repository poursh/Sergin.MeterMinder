# Domain events and the outbox

There are two kinds of event:

- A **domain event** stays inside its module. It runs in the same transaction.
- An **integration event** leaves the module through the outbox.

## Domain events

- An aggregate calls `Raise(IDomainEvent)`.
- `EventDispatcherInterceptor` dispatches them inside `SaveChangesAsync`, before the transaction opens.
- A handler implements `IDomainEventHandler<TEvent>` in `.Application`. MediatR finds it.
- A handler runs on the same `DbContext`. What it adds rides on the same save. If it throws, nothing is saved.
- **A handler never calls `SaveChangesAsync`.**
- The synchronous `SaveChanges` throws when events are pending.

## Integration events

An integration event is a `sealed record` in the producer's `.Application.Contracts`:

```csharp
[IntegrationEventName("dm.device.created.v1")]
public sealed record DeviceCreatedIntegrationEvent(...) : IIntegrationEvent;
```

- The wire name format is `<schema>.<aggregate>.<verb>.v1`. A missing or duplicate name fails host start.

### Produce

- Write an `IIntegrationEventTranslator<TDomainEvent>` in `.Application`.
- The outbox row is written in the same save as the aggregate change.
- A domain event without a translator writes no row.

### Consume

- Implement `IIntegrationEventHandler<TEvent>` in the consumer's `.Application`. Reference the producer's Contracts.
- Derive from `InboxIntegrationEventHandler<TEvent, TUnitOfWork>` to get duplicate protection and one save.
- Delivery is **at least once and unordered**. A plain handler must be idempotent.
- Every delivery runs as the relay identity, a system user that passes every permission check.

### Opt a module in

- The `DbContext` implements `IOutboxDbContext` and calls `modelBuilder.ApplyOutbox()`.
- The tables are in the module's migration.
- Today `dm`, `ua` and `dc` opt in.

### Relay

- `OutboxRelayService` claims rows with `FOR UPDATE SKIP LOCKED`, delivers each in a new scope, and marks it done or failed.
- Retry backoff: `min(2^attempts, 300)` seconds. Dead after `MaxAttempts`.
- A host that composes only one module's DbContext may write that module's rows without relaying them: `Hosts.DeviceCommunication.Connector` removes `OutboxRelayService` and `Hosts.All` relays the `dc` outbox from the shared database.
- Settings `Sergin:Outbox`: `PollInterval` 5 s, `BatchSize` 20, `MaxAttempts` 10, `Retention` 7 d, `PurgeInterval` 1 h.

### Transport

- Default: `InProcessIntegrationEventDispatcher`, in the same process.
- A broker replaces it by registering an `IIntegrationEventDispatcher` before `AddSerginBlazorApp`. Do not mix in-process and broker delivery in one process: that delivers twice.

## Live events

| Event | Producer | Consumer |
|---|---|---|
| `sk.scopes.moved.v1` | UserAccess | every module context: rewrites `scope_path` |
| `dm.device.created.v1`, `updated.v1`, `deleted.v1` | DeviceManagement | DeviceCommunication |
| `dm.device.gateway-set.v1` (null gateway: unregistered) | DeviceManagement | DeviceCommunication |
| `dm.manufacturer.updated.v1` | DeviceManagement | DeviceCommunication |
| `dm.device-model.added.v1` (with the kind), `renamed.v1`, `removed.v1` | DeviceManagement | DeviceCommunication |
| `dc.device.read.v1` (no energy for a gateway) | DeviceCommunication | none yet |
| `dc.device.firmware-reported.v1` | DeviceCommunication (the record is DeviceManagement's: it consumes it) | DeviceManagement |

Design: `docs/superpowers/specs/2026-09-13-outbox-design.md`. Read it before you add an event.
