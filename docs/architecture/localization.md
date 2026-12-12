# Localization

Every text a person sees is declared in code with its English default. The database holds translations only (Settings module, `/st/languages`).
Look texts up through `IStringLocalizer`.

Full mechanics: `src/SharedKernel/Sergin.SharedKernel.Application/CLAUDE.md`, "Localization". Design: `docs/superpowers/specs/2026-11-05-localization-design.md`.

## Where to declare a text

| Text | Class | Project |
|---|---|---|
| Field labels, error texts, `Singular`, texts Application code reads | `<Aggregate>Texts` | `.Application.Configurations`, root's folder |
| Titles, actions, confirms, overview figures that only pages show | `<Aggregate>UiTexts` | `.Presentation.Blazor`, aggregate folder |
| Module menu title | `<Module>UiTexts` | RCL root |
| Shared verbs (Create, Edit, Delete, Save, Cancel...) | `CommonTexts` | SharedKernel. Reuse, do not redeclare. |

```csharp
public static class DeviceTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceManagement", "Devices");
    public static readonly FieldText DeviceId = Category.Field("DeviceId", "Device ID", placeholder: "...");
}

public static class DeviceUiTexts
{
    private static readonly TextCategory category = DeviceTexts.Category;
    public static readonly TextDefinition DeleteConfirm = category.Text("DeleteConfirm", "Delete {DeviceId}?");
}
```

- The field name is the command's property name.
- Placeholders are named (`{DeviceId}`), never positional.
- Keys are kebab case under the module: `device-management.devices.fields.device-id.label`. SharedKernel's are `common.*`.
- `UiTextPlacementTests` refuses a `FieldText` or error text in an RCL.
- Host start refuses a duplicate key, one key with two defaults, a malformed key, or a key outside the module.

## Configure

In the aggregate's feature configuration:

```csharp
builder.Texts(DeviceTexts.Category);
builder.Named(DeviceTexts.Singular);
```

- A request whose type names the root uses that category.
- `Id`, `RootId` and `ExpectedCount` are hidden automatically.
- Hide any other property no person sees with `builder.NotShown(x => x.Name)`.
- Host start refuses a shown property with no `FieldText` (`FieldTextGuard`).

## Using texts

- Components take `TextDefinition`, not strings. A literal label does not compile.
- In a code-behind: `Localizer.Text(DeviceUiTexts.DeleteConfirm, new { DeviceId = id })`.
- User data goes through data forms (`SerginBreadcrumb.Data(...)`) and shows as stored.
- Validation messages come from `common.validation.*`. The field name in them is the `FieldText` label. No `.WithName` needed.
- A domain error carries its key: `ErrorText.Of(<Aggregate>ErrorKeys.X)`. Write the key once in `<Aggregate>ErrorKeys` in `.Domain` and declare it in the texts class.

## Culture

- The culture is ASP.NET Core's culture cookie, set by `/culture/set?culture=…&redirectUri=…`. A change reloads the page.
- Only a published language is accepted. A translator may preview a draft.
- Default: `Sergin:Localization:DefaultCulture` (`en`).
- Right-to-left cultures render `<html dir="rtl">` and use the self-hosted Vazirmatn font.
- Dates and figures go through `ICultureFormatter` (Persian calendar and digits for `fa`). Ids, codes and user data keep Latin digits.

## Proof

`PseudoLocaleSweepTests` renders pages under a pseudo-locale. Any visible text that is not from the catalog fails it.
Add a new page's route there.
