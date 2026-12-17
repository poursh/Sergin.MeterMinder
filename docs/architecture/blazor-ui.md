# Blazor UI

Applies to every `.Presentation.Blazor` project and to SharedKernel's shared components.
Generated views in depth: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/CLAUDE.md`, "Generated aggregate views".

## Theme and design system

The look is the Meter Minder design system (the published Design System artifact). The host applies it:

- `src/Hosts/Sergin.MeterMinder.Hosts.All/Theming/MeterMinderTheme.cs`: the `MudTheme` (palette light and dark, IBM Plex type on MudBlazor's `Typo` scale, layout sizes), passed to the shell through `SerginThemeOptions`. Bump `MeterMinderTheme.Version` with any change, or browsers keep the theme they stored.
- `wwwroot/fonts/ibm-plex/`: IBM Plex Sans and Mono, self-hosted (OFL). Right-to-left cultures keep Vazirmatn (`wwwroot/fonts/vazirmatn/`).
- `wwwroot/app.css`: what a `MudTheme` cannot say: the dark drawer's active entry, the app bar hairline, flat filled buttons, the table header, the focus ring, `.sergin-code` (mono, for serials, OBIS codes and addresses) and `.sergin-num` (tabular figures).
- Take colours from `--mud-palette-*` variables or `Color.*`, never a literal, so light and dark both work.

## Dispatcher

Inject `ISerginDispatcher`. Never `ISender` or `IMediator`.

Reason: in Blazor Server, "scoped" means the circuit, which lives as long as the browser tab. A `DbContext` resolved there would live that long too.
`ScopedSerginDispatcher` opens a new DI scope per send.

- It is registered **scoped**. Do not make it a singleton. It copies the caller's `IUserContext` into each new scope; a singleton would lose it and every permission check would fail. `DispatcherUserContextTests` guards this.
- In tests, resolve it from `factory.Services.CreateScope()`, not from `factory.Services`.

```csharp
ErrorOr<DeviceQueryResponse> one = await Dispatcher.SendAsync(new GetDeviceByIdQueryCommand(Id));
ErrorOr<ListQueryResponse<GetDeviceListItem>> page =
    await Dispatcher.SendAsync(new GetDeviceListQueryCommand(Paggination.Create(pageSize, state.Page + 1)), ct); // MudBlazor pages are 0-based
ErrorOr<Versioned<DeviceQueryResponse>> versioned = await Dispatcher.SendVersionedAsync(request, version);
```

## Files

- `.razor` holds markup only. All C# goes in `.razor.cs`. No `@code` blocks: the analyzers do not check code inside them.
- Code-behind: `public sealed partial class`, `[Inject] private IFoo Foo { get; set; } = default!;`, `[Parameter] public Guid Id { get; set; }`.
- Folders: `<Aggregate>/Pages/` (routable), `<Aggregate>/Components/` (not routable), `<Aggregate>/Models/` (form models).
- Form models are `public sealed class` with **no DataAnnotations**.
- Put `@using` lines in `_Imports.razor`, not in single files.

## Pages and views

- Every aggregate's pages are generated from its command types and its `<Root>ViewConfiguration : IAggregateViewConfiguration<TRoot>`. A root without one is refused.
- A page is three lines: `@page`, `@layout SerginPageLayout`, one generated view.
- Reference configurations:
  - `Devices/DeviceViewConfiguration.cs`: a plain root.
  - `Manufacturers/ManufacturerViewConfiguration.cs`: a child entity, slot components, `DisabledWhen`.
  - Settings `Languages/`, `Translations/`: inline and dialog edits, links, `ListUnder`.
  - UserAccess `Users/`, `Roles/`, `Scopes/`: sections, `BelongsTo`, move, `Tree<T>`.
- A hand-written page is the last resort.
- A view never navigates itself. It calls `await Host.LeaveAsync(href)` through `[CascadingParameter] SerginViewHost Host`.
- A tree (scopes) is a layout. All its pages share it, so the tree keeps its state between pages.
- A panel-like element (a framed, shaded or bordered block) is a `MudPaper`. Never a `<div>` with a CSS border, background or shadow. Use `Outlined="true"` for a framed panel, `Elevation="0"` for a flat one.

## Detail panels

A module adds a block to another module's generated detail page without that module knowing it.

- **Key.** The owner's view declares `PanelKey("dm.device")` on a root view, or on a child view (`child.PanelKey(...)`). A key names exactly one detail view.
- **Configuration.** The adding module writes an `IDetailPanelConfiguration` with a parameterless constructor: `panels.For("dm.device").Add<DeviceProfilePanel>(order: 100)`. The assembly scan that finds view configurations finds it.
- **Component.** It takes `[Parameter, EditorRequired] public SerginDetailPanelContext Context { get; set; }`: `RecordId`, `ParentId` (the root's id on a child page, else null) and `Generation`. `Generation` moves on the header's Reload and after a write that keeps the page open, so a panel that loads its own data reads it again.
- **Where.** The root detail view draws its panels after the entities slot and before its sections. The child detail view draws them after its fields. Nothing renders before the record has loaded.
- **Guard.** A panel for a key no view declares, or one key declared by two views, stops the host at start.
- **Failure.** Each panel sits in its own `ErrorBoundary`. A panel that throws becomes one `MudAlert` line (`ShellTexts.Pages.PanelFailed`) and the page keeps its fields and the other panels.

## Errors

Both go through `IUiErrorPresenter`, so UI and API show the same text:

- `ErrorPresenter.Notify(result.FirstError)`: a snackbar. Lists and actions. A create submit uses `Notify(result.Errors)`: one snackbar per error.
- `problem = ErrorPresenter.Present(result.FirstError)` bound to `<SerginProblemPanel>`: an inline alert. Detail pages.

## Forms

Forms are `MudForm`, validated by the pipeline's own validator. `SerginFormView` does this for you. A hand-written form copies this shape:

```razor
<MudForm @ref="form" Model="model" Validation="@validation" @bind-IsValid="isValid"
         SuppressImplicitSubmission="false" onsubmit="@OnSubmit">
    <MudTextField @bind-Value="model.X" For="@(() => model.X)" Immediate="true" />
    <MudButton ButtonType="ButtonType.Submit" Disabled="@(submitting || !isValid)">...</MudButton>
</MudForm>
```

```csharp
protected override void OnInitialized() => validation = FormValidator.RulesFor(ToCommand);
private EventCallback OnSubmit => EventCallback.Factory.Create(this, SubmitAsync);
private async Task SubmitAsync()
{
    await form.ValidateAsync();
    if (!form.IsValid) return;
    // dispatch ToCommand()
}
```

Why each part:

- `onsubmit` is lowercase without `@`. It passes through to the `<form>` element.
- `OnSubmit` is an `EventCallback`, not a delegate, so the page re-renders.
- `SuppressImplicitSubmission="false"`: the default `true` blocks Enter.
- Call `ValidateAsync()`. `Validate()` is obsolete and fails the build.
- One `ToCommand()` feeds both validation and submit, so they cannot differ.
- Command property names equal form model property names. That is how field rules are found.

Do not use `EditForm` or `DataAnnotationsValidator`. One rule source only.

## Breadcrumbs and headers

- Each page declares `Trail`, its steps below Home. The shell adds Home and the module group.
- A section step comes from navigation: `SerginBreadcrumb.Of(DeviceManagementNavigation.Devices)`.
- The last step is the current page and has no link.
- No "Back to…" buttons. The parent crumb is the back link.
- `SerginPageHeader` holds the trail and the icon buttons (reload, copy link, info, help).

## Lists

- `SerginAggregateList<TItem>`: server-paged table, quick search (`Term`), sort labels (field ids), filter panel, row commands.
- Only the ID column links to the detail page.
- Bulk actions send the row command once per item (`SerginBulk.RunAsync`). There is no bulk command on the server.
- Every delete confirm uses `IDialogService.ConfirmDeleteAsync`. A row delete reads the version just before it.
- An action whose permission the user lacks is hidden.
