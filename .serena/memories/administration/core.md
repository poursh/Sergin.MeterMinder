# Administration modules

Three submodules under `src/Modules/Administration/`. Each guide: `<Module>/.claude/CLAUDE.md`. They share one navigation group, `SerginNavGroups.Administration`.

## UserAccess (`ua`)

- Scoped RBAC: roles belong to a scope-tree node and are assigned to users per scope. Keycloak only authenticates; all permissions come from `ua`.
- Scope, role and assignment commands: the configuration passes on any scope, so the handler must check the target scope with `IScopeAuthorization`. A move checks both ends.
- A write that changes grants, scopes or `IsActive` calls `IAuthorizationCacheInvalidator.Invalidate()` after `SaveChangesAsync`.
- `ProvisionExternalUserCommand` must never require a permission or check `UserName` uniqueness; either breaks sign-in.

## Settings (`st`)

- Languages and translations; implements SharedKernel's `ITranslationStore`. English is the in-code default and cannot be added as a language.
- Every write refreshes the translation cache after save.
- Declare `Texts(...)` together with `Permissions(...)`; adding it later moves label keys and orphans translations.

## Notifications (`nt`)

- Stores and shows; the producer decides whether and whom to notify, through `INotificationOutbox`.
- `NotificationVisibilitySql` is the one reach predicate for reads and receipts. Do not write a second one.
- Not versioned and not scoped: read by reach, not by current scope.
