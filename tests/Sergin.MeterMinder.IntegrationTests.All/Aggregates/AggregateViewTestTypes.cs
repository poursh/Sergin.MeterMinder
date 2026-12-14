using Sergin.MeterMinder.IntegrationTests.All.Aggregates.BadOverviewTargets;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.BelongsToGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.MoveGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.BrokenChildViews;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.ConfirmGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.HardenedGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.UnlistedTargets;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.UnresolvedFilters;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Actions;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates;

// Test-only roots, requests and view configurations. The registry tests build their own AggregateViewRegistry from the
// configurations they name (AggregateViewTestRegistry.Build); only the generated-view probe host (ViewProbeTestHost)
// registers the probe into a test host, never into the real one.

// ---- The probe root and its requests ----

internal sealed record ViewProbeId(Guid Value);

internal sealed record ViewProbeName(string Value);

internal sealed class ViewProbe : AggregateRoot<ViewProbeId>;

internal static class ViewProbePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.tst.view-probes.read", "View view probes");

    public static PermissionDefinition Update { get; } = PermissionDefinition.Create("permission.tst.view-probes.update", "Change view probes");

    public static PermissionDefinition Run { get; } = PermissionDefinition.Create("permission.tst.view-probes.run", "Run view probes");
}

public static class ViewProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "ViewProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "View probe");

    public static TextDefinition Title { get; } = Category.Text("Title", "View probes");

    public static TextDefinition Run { get; } = Category.Text("Run", "Run probe");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");

    public static FieldText OwnerId { get; } = Category.Field(nameof(OwnerId), "Owner");
}

internal sealed class ViewProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ViewProbe>
{
    public void Configure(AggregateFeatureBuilder<ViewProbe> builder) =>
        builder.Audited().Versioned()
            .Permissions(ViewProbePermissions.Read, ViewProbePermissions.Update, ViewProbePermissions.Run)
            .Texts(ViewProbeTexts.Category)
            .Named(ViewProbeTexts.Singular);
}

/// <summary>Its name is a value object, so a generated view proves it shows the wrapped value, not the record.</summary>
internal sealed record ViewProbeResponse(Guid Id, ViewProbeName Name, int Hits);

internal sealed record GetViewProbeQuery(ViewProbeId Id) : IQuery<ViewProbeResponse>, IGetOneQuery<ViewProbe, ViewProbeId>;

/// <summary>What the probe's entity overview shows: one figure.</summary>
internal sealed record ViewProbeOverview(int Figure);

internal sealed record GetViewProbeOverviewQuery(ViewProbeId Id) : IQuery<ViewProbeOverview>, IEntityOverviewQuery<ViewProbe, ViewProbeId>;

internal sealed record GetViewProbeAuditQuery(ViewProbeId Id) : IQuery<AuditInfo>, IAuditQuery<ViewProbe, ViewProbeId>;

internal sealed record ViewProbeListItem(Guid Id, string Name);

internal sealed record ListViewProbesQuery : ListQuery<ViewProbeListItem>, IListOf<ViewProbe>
{
    public ListViewProbesQuery(Paggination paggination)
        : base(paggination)
    {
    }
}

/// <summary>The probe list's fields: two identifier filters, one naming a root and one a child under it.</summary>
public static class ViewProbeListFields
{
    public static ListFieldSet Set { get; } = ListFieldSet.Create(
        ListField.SortOnly("name"),
        ListField.FilterOnly("viewOwnerId", ListFieldKind.Identifier, FilteringType.equals),
        ListField.FilterOnly("viewPartId", ListFieldKind.Identifier, FilteringType.equals));
}

internal sealed record CreateViewProbeCommand(ViewProbeName Name, ViewOwnerId OwnerId) : ICommand, ICreateCommand<ViewProbe, ViewProbeId>;

internal sealed record RunViewProbeCommand(ViewProbeId Id) : ITaskCommand<ViewProbe, ViewProbeId>, ISelectable;

internal sealed class RunViewProbeCommandConfiguration : ICommandConfiguration<RunViewProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<RunViewProbeCommand> builder) =>
        builder.RequirePermissions(ViewProbePermissions.Run).Task(task => task.Schedulable().Name("tst.view-probes.run"));
}

internal sealed record DeleteViewProbeCommand(ViewProbeId Id) : ICommand, IDeleteCommand<ViewProbe, ViewProbeId>;

/// <summary>The valid configuration every registry test reads.</summary>
internal sealed class ViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Title(ViewProbeTexts.Title)
            .Routes("/tst/view-probes", id => $"/tst/view-probes/{id}");

        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);

        view.Slot<ViewProbeOverviewSlot>(SerginViewSlot.DetailOverview);
    }
}

// ---- A versioned root with set-property commands in each edit mode ----

internal sealed record EditProbeId(Guid Value);

internal sealed record EditProbeName(string Value);

internal sealed record EditProbeTitle(string Value);

internal sealed class EditProbe : AggregateRoot<EditProbeId>;

/// <summary>A choice an inline set-property command edits in place.</summary>
public enum ProbeColor
{
    Red,
    Green,
}

internal static class EditProbePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.tst.edit-probes.read", "View edit probes");

    public static PermissionDefinition Update { get; } = PermissionDefinition.Create("permission.tst.edit-probes.update", "Change edit probes");
}

public static class EditProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "EditProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Edit probe");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");

    public static FieldText Color { get; } = Category.Field(nameof(Color), "Color");

    public static FieldText Title { get; } = Category.Field(nameof(Title), "Headline");

    public static EnumTexts<ProbeColor> ColorValues { get; } =
        Category.Values((ProbeColor.Red, "Crimson", null), (ProbeColor.Green, "Emerald", null));
}

internal sealed class EditProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<EditProbe>
{
    public void Configure(AggregateFeatureBuilder<EditProbe> builder) =>
        builder.Versioned()
            .Permissions(EditProbePermissions.Read, EditProbePermissions.Update)
            .Texts(EditProbeTexts.Category)
            .Named(EditProbeTexts.Singular);
}

internal sealed record EditProbeResponse(Guid Id, EditProbeName Name, ProbeColor Color, EditProbeTitle Title);

internal sealed record GetEditProbeQuery(EditProbeId Id) : IQuery<EditProbeResponse>, IGetOneQuery<EditProbe, EditProbeId>;

/// <summary>Inline with a text value: a form card in the detail body, its button labelled Rename.</summary>
internal sealed record RenameProbeCommand(EditProbeId Id, EditProbeName Name) : ICommand, ISetPropertyCommand<EditProbe, EditProbeId>;

/// <summary>Inline with a choice: the detail field itself becomes a select.</summary>
internal sealed record SetProbeColorCommand(EditProbeId Id, ProbeColor Color) : ICommand, ISetPropertyCommand<EditProbe, EditProbeId>;

/// <summary>Undeclared, so Dialog: an action on the detail bar labelled by its field.</summary>
internal sealed record RetitleProbeCommand(EditProbeId Id, EditProbeTitle Title) : ICommand, ISetPropertyCommand<EditProbe, EditProbeId>;

internal sealed class RenameProbeCommandConfiguration : ICommandConfiguration<RenameProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<RenameProbeCommand> builder) => builder.RequirePermissions(EditProbePermissions.Update);
}

internal sealed class SetProbeColorCommandConfiguration : ICommandConfiguration<SetProbeColorCommand>
{
    public void Configure(CommandConfigurationBuilder<SetProbeColorCommand> builder) => builder.RequirePermissions(EditProbePermissions.Update);
}

internal sealed class RetitleProbeCommandConfiguration : ICommandConfiguration<RetitleProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<RetitleProbeCommand> builder) => builder.RequirePermissions(EditProbePermissions.Update);
}

internal sealed class EditProbeViewConfiguration : IAggregateViewConfiguration<EditProbe>
{
    public void Configure(AggregateViewBuilder<EditProbe> view)
    {
        view.Command<RenameProbeCommand>().Label(CommonTexts.Rename).Edit(SerginEditMode.Inline);
        view.Command<SetProbeColorCommand>().Edit(SerginEditMode.Inline);
    }
}

// ---- A versioned root whose transition asks first, whose delete asks for a value, and whose id is shown ----

internal sealed record ConfirmProbeId(Guid Value);

internal sealed record ConfirmProbeTitle(string Value);

internal sealed class ConfirmProbe : AggregateRoot<ConfirmProbeId>;

internal static class ConfirmProbePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.tst.confirm-probes.read", "View confirm probes");

    public static PermissionDefinition Update { get; } = PermissionDefinition.Create("permission.tst.confirm-probes.update", "Change confirm probes");
}

public static class ConfirmProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "ConfirmProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Confirm probe");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");

    public static FieldText Title { get; } = Category.Field(nameof(Title), "Headline");

    public static FieldText Cascade { get; } = Category.Field(nameof(Cascade), "Also delete what it holds");

    /// <summary>The label the shown id field is given.</summary>
    public static TextDefinition Reference { get; } = Category.Text("Reference", "Reference");

    public static TextDefinition Archive { get; } = Category.Text("Archive", "Archive");

    public static TextDefinition ArchiveTitle { get; } = Category.Text("ArchiveTitle", "Archive probe");

    public static TextDefinition ArchiveText { get; } = Category.Text("ArchiveText", "Archive {Name}?");

    public static TextDefinition ArchiveConfirm { get; } = Category.Text("ArchiveConfirm", "Archive now");

    public static TextDefinition DeleteText { get; } = Category.Text("DeleteText", "Delete {Name} for good?");
}

internal sealed class ConfirmProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ConfirmProbe>
{
    public void Configure(AggregateFeatureBuilder<ConfirmProbe> builder) =>
        builder.Versioned()
            .Permissions(ConfirmProbePermissions.Read, ConfirmProbePermissions.Update)
            .Texts(ConfirmProbeTexts.Category)
            .Named(ConfirmProbeTexts.Singular);
}

internal sealed record ConfirmProbeResponse(Guid Id, string Name, ConfirmProbeTitle Title);

internal sealed record GetConfirmProbeQuery(ConfirmProbeId Id) : IQuery<ConfirmProbeResponse>, IGetOneQuery<ConfirmProbe, ConfirmProbeId>;

internal sealed record ConfirmProbeListItem(Guid Id, string Name);

/// <summary>Gives the probe its list route, which a detail delete leaves to; nothing here sends it.</summary>
internal sealed record ListConfirmProbesQuery : ListQuery<ConfirmProbeListItem>, IListOf<ConfirmProbe>
{
    public ListConfirmProbesQuery(Paggination paggination)
        : base(paggination)
    {
    }
}

/// <summary>A transition declared with Confirm(...): it asks before it is sent.</summary>
internal sealed record ArchiveConfirmProbeCommand(ConfirmProbeId Id) : ICommand, ITransitionCommand<ConfirmProbe, ConfirmProbeId>;

/// <summary>A Dialog set-property command: a sent value moves the generation and tells the host.</summary>
internal sealed record RetitleConfirmProbeCommand(ConfirmProbeId Id, ConfirmProbeTitle Title) : ICommand, ISetPropertyCommand<ConfirmProbe, ConfirmProbeId>;

/// <summary>A delete that asks for a value in its confirm; selectable, so only the confirm-values rule keeps it off the bulk bar.</summary>
internal sealed record DeleteConfirmProbeCommand(ConfirmProbeId Id, bool Cascade) : ICommand, IDeleteCommand<ConfirmProbe, ConfirmProbeId>, ISelectable;

internal sealed class ArchiveConfirmProbeCommandConfiguration : ICommandConfiguration<ArchiveConfirmProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<ArchiveConfirmProbeCommand> builder) => builder.RequirePermissions(ConfirmProbePermissions.Update);
}

internal sealed class RetitleConfirmProbeCommandConfiguration : ICommandConfiguration<RetitleConfirmProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<RetitleConfirmProbeCommand> builder) => builder.RequirePermissions(ConfirmProbePermissions.Update);
}

internal sealed class DeleteConfirmProbeCommandConfiguration : ICommandConfiguration<DeleteConfirmProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<DeleteConfirmProbeCommand> builder) => builder.RequirePermissions(ConfirmProbePermissions.Update);
}

internal static class ConfirmProbeRoutes
{
    public const string List = "/tst/confirm-probes";

    public static string Detail(Guid id) => $"/tst/confirm-probes/{id}";
}

internal sealed class ConfirmProbeViewConfiguration : IAggregateViewConfiguration<ConfirmProbe>
{
    public void Configure(AggregateViewBuilder<ConfirmProbe> view)
    {
        view.Routes(ConfirmProbeRoutes.List, ConfirmProbeRoutes.Detail);
        view.Detail<ConfirmProbeResponse>(detail => detail.Field(x => x.Id).Shown().Label(ConfirmProbeTexts.Reference));
        view.Command<ArchiveConfirmProbeCommand>()
            .Label(ConfirmProbeTexts.Archive)
            .Confirm(ConfirmProbeTexts.ArchiveTitle, ConfirmProbeTexts.ArchiveText, ConfirmProbeTexts.ArchiveConfirm);
        view.Command<DeleteConfirmProbeCommand>().ConfirmDelete(CommonTexts.Delete, ConfirmProbeTexts.DeleteText);
    }
}

// ---- A self-parented root read as a tree, and a root that belongs to it (a scope and a role, in miniature) ----

internal sealed record ParentProbeId(Guid Value);

internal sealed class ParentProbe : AggregateRoot<ParentProbeId>;

internal sealed record ChildProbeId(Guid Value);

internal sealed class ChildProbe : AggregateRoot<ChildProbeId>;

internal sealed record ParentProbeTagId(Guid Value);

/// <summary>A child entity of the probe parent drawn by its own component (Section&lt;T&gt;()), read as one unpaged list.</summary>
internal sealed class ParentProbeTag : Entity<ParentProbeTagId>;

internal static class ParentProbePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.tst.probe-parents.read", "View probe parents");

    public static PermissionDefinition Create { get; } = PermissionDefinition.Create("permission.tst.probe-parents.create", "Create probe parents");

    public static PermissionDefinition Move { get; } = PermissionDefinition.Create("permission.tst.probe-parents.move", "Move probe parents");
}

public static class ParentProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "ParentProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Probe parent");

    public static TextDefinition Title { get; } = Category.Text("Title", "Probe parents");

    public static TextDefinition NewChild { get; } = Category.Text("NewChild", "New child parent");

    public static TextDefinition Move { get; } = Category.Text("Move", "Move probe");

    public static TextDefinition Tag { get; } = Category.Text("Tag", "Probe tag");

    public static TextDefinition Filter { get; } = Category.Text("Filter", "Filter probes…");

    public static TextDefinition Prompt { get; } = Category.Text("Prompt", "Pick a probe");

    public static TextDefinition PromptHint { get; } = Category.Text("PromptHint", "Pick one to see its parts.");

    public static TextDefinition Kids { get; } = Category.Text("Kids", "Kid probes");

    public static TextDefinition NoKids { get; } = Category.Text("NoKids", "No kid probes.");

    public static TextDefinition ParentLabel { get; } = Category.Text("ParentLabel", "Parent probe");

    public static TextDefinition NoParent { get; } = Category.Text("NoParent", "No parent.");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");

    public static FieldText NewParentId { get; } = Category.Field(nameof(NewParentId), "Move under");
}

public static class ChildProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "ChildProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Child probe");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Child name");

    public static FieldText OwnerId { get; } = Category.Field(nameof(OwnerId), "Owner");

    public static FieldText Tags { get; } = Category.Field(nameof(Tags), "Tags");

    public static FieldText Cascade { get; } = Category.Field(nameof(Cascade), "Also delete its tags");

    /// <summary>The create form's label for Name, in place of its field text's.</summary>
    public static TextDefinition NameOnCreate { get; } = Category.Text("NameOnCreate", "Name of the new child");
}

internal sealed class ParentProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ParentProbe>
{
    public void Configure(AggregateFeatureBuilder<ParentProbe> builder) =>
        builder.Permissions(ParentProbePermissions.Read, ParentProbePermissions.Create, ParentProbePermissions.Move)
            .Texts(ParentProbeTexts.Category)
            .Named(ParentProbeTexts.Singular);
}

internal sealed class ChildProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ChildProbe>
{
    public void Configure(AggregateFeatureBuilder<ChildProbe> builder) =>
        builder.Texts(ChildProbeTexts.Category).Named(ChildProbeTexts.Singular);
}

/// <summary>A top-level parent has no parent: a null id.</summary>
internal sealed record ParentProbeResponse(Guid Id, string Name, Guid? ParentId, string? ParentName);

internal sealed record GetParentProbeQuery(ParentProbeId Id) : IQuery<ParentProbeResponse>, IGetOneQuery<ParentProbe, ParentProbeId>;

internal sealed record ParentProbeTreeItem(Guid Id, Guid? ParentId, string Name);

/// <summary>The parents are read as a tree, not listed: their list route names the tree's page, and the Move dialog reads it.</summary>
internal sealed record GetParentProbeTreeQuery : IQuery<IReadOnlyList<ParentProbeTreeItem>>, ITreeQuery<ParentProbe>;

/// <summary>Moves a parent under another: the dialog picks the new parent from the tree.</summary>
internal sealed record MoveParentProbeCommand(ParentProbeId Id, ParentProbeId NewParentId) : ICommand, IMoveCommand<ParentProbe, ParentProbeId>;

internal sealed class MoveParentProbeCommandConfiguration : ICommandConfiguration<MoveParentProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<MoveParentProbeCommand> builder) => builder.RequirePermissions(ParentProbePermissions.Move);
}

internal sealed record ParentProbeTagItem(Guid Id, string Label);

/// <summary>Unpaged, which no generated child list could send: only a Section child may have one.</summary>
internal sealed record GetParentProbeTagsQuery(ParentProbeId RootId)
    : IQuery<IReadOnlyCollection<ParentProbeTagItem>>, IChildListOf<ParentProbe, ParentProbeId, ParentProbeTag>;

/// <summary>A Label with no field text: a generated add form would be refused, a Section child's is never built.</summary>
internal sealed record AddParentProbeTagCommand(ParentProbeId RootId, string Label)
    : ICommand, IAddChildCommand<ParentProbe, ParentProbeId, ParentProbeTag, ParentProbeTagId>;

internal sealed record ProbeCreatedResponse(Guid Id) : ICreatedResponse;

/// <summary>Created under a parent of its own kind: the parent's detail bar links to its create form with the parent's id.</summary>
internal sealed record CreateParentProbeCommand(string Name, ParentProbeId ParentId)
    : ICommand<ProbeCreatedResponse>, ICreateCommand<ParentProbe, ParentProbeId>, IUnderParent<ParentProbe, ParentProbeId>;

internal sealed class CreateParentProbeCommandConfiguration : ICommandConfiguration<CreateParentProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<CreateParentProbeCommand> builder) => builder.RequirePermissions(ParentProbePermissions.Create);
}

internal sealed record DeleteParentProbeCommand(ParentProbeId Id) : ICommand, IDeleteCommand<ParentProbe, ParentProbeId>;

internal sealed record ChildProbeResponse(Guid Id, string Name, Guid OwnerId, string OwnerName);

internal sealed record GetChildProbeQuery(ChildProbeId Id) : IQuery<ChildProbeResponse>, IGetOneQuery<ChildProbe, ChildProbeId>;

/// <summary>Its owner is filled from the form view's ParentId; its tags, a collection, are edited by a configured component.</summary>
internal sealed record CreateChildProbeCommand(string Name, ParentProbeId OwnerId, IReadOnlyCollection<string> Tags)
    : ICommand<ProbeCreatedResponse>, ICreateCommand<ChildProbe, ChildProbeId>;

/// <summary>A delete that asks for a value, so the leave target is proved on the delete-with-values path too.</summary>
internal sealed record DeleteChildProbeCommand(ChildProbeId Id, bool Cascade) : ICommand, IDeleteCommand<ChildProbe, ChildProbeId>;

internal static class ParentProbeRoutes
{
    public const string List = "/tst/probe-parents";

    public const string Create = "/tst/probe-parents/new";

    public static string Detail(Guid id) => $"/tst/probe-parents/{id}";
}

internal static class ChildProbeRoutes
{
    public const string Create = "/tst/child-probes/new";

    public static string Detail(Guid id) => $"/tst/child-probes/{id}";
}

internal sealed class ParentProbeViewConfiguration : IAggregateViewConfiguration<ParentProbe>
{
    public void Configure(AggregateViewBuilder<ParentProbe> view)
    {
        view.Title(ParentProbeTexts.Title);
        view.Routes(ParentProbeRoutes.List, ParentProbeRoutes.Detail, ParentProbeRoutes.Create);
        view.BelongsTo<ParentProbe, ParentProbeResponse>(parent => parent.ParentId, parent => parent.ParentName);
        view.Command<CreateParentProbeCommand>().Label(ParentProbeTexts.NewChild);
        view.Tree<ParentProbeTreeItem>(tree => tree.Title(item => item.Name)
            .Icon(i => i.ParentId is null ? "root-icon" : "node-icon")
            .Filter(ParentProbeTexts.Filter)
            .Prompt(ParentProbeTexts.Prompt, ParentProbeTexts.PromptHint, "prompt-icon")
            .Children(ParentProbeTexts.Kids, ParentProbeTexts.NoKids));
        view.Detail<ParentProbeResponse>(detail => detail.Field(parent => parent.ParentName)
            .Label(ParentProbeTexts.ParentLabel)
            .Link(parent => $"/tst/probe-parents/{parent.ParentId}")
            .WhenEmpty(ParentProbeTexts.NoParent));
        view.Command<MoveParentProbeCommand>().Label(ParentProbeTexts.Move).AppliesWhen<ParentProbeResponse>(parent => parent.ParentId is not null);
        view.Child<ParentProbeTag>(child => child.Named(ParentProbeTexts.Tag).Section<ParentProbeTagsSection>());
    }
}

/// <summary>ParentProbe's view with a tree that declares only its title, for the tree defaults.</summary>
internal sealed class PlainTreeProbeViewConfiguration : IAggregateViewConfiguration<ParentProbe>
{
    public void Configure(AggregateViewBuilder<ParentProbe> view)
    {
        view.Title(ParentProbeTexts.Title);
        view.Routes(ParentProbeRoutes.List, ParentProbeRoutes.Detail, ParentProbeRoutes.Create);
        view.Command<CreateParentProbeCommand>().Label(ParentProbeTexts.NewChild);
        view.Tree<ParentProbeTreeItem>(tree => tree.Title(item => item.Name));
        view.Command<MoveParentProbeCommand>().Label(ParentProbeTexts.Move);
        view.Child<ParentProbeTag>(child => child.Named(ParentProbeTexts.Tag).Section<ParentProbeTagsSection>());
    }
}

/// <summary>ParentProbe's view with a tree and a detail route but no list route.</summary>
internal sealed class NoListRouteTreeProbeViewConfiguration : IAggregateViewConfiguration<ParentProbe>
{
    public void Configure(AggregateViewBuilder<ParentProbe> view)
    {
        view.Title(ParentProbeTexts.Title);
        view.Routes(detail: ParentProbeRoutes.Detail, create: ParentProbeRoutes.Create);
        view.Command<CreateParentProbeCommand>().Label(ParentProbeTexts.NewChild);
        view.Tree<ParentProbeTreeItem>(tree => tree.Title(item => item.Name));
        view.Command<MoveParentProbeCommand>().Label(ParentProbeTexts.Move);
        view.Child<ParentProbeTag>(child => child.Named(ParentProbeTexts.Tag).Section<ParentProbeTagsSection>());
    }
}

internal sealed class ChildProbeViewConfiguration : IAggregateViewConfiguration<ChildProbe>
{
    public void Configure(AggregateViewBuilder<ChildProbe> view)
    {
        view.Routes(detail: ChildProbeRoutes.Detail, create: ChildProbeRoutes.Create);
        view.BelongsTo<ParentProbe, ChildProbeResponse>(child => child.OwnerId, child => child.OwnerName);
        view.Form<CreateChildProbeCommand>(form =>
        {
            form.Parent(command => command.OwnerId);
            form.Field(command => command.Name).Label(ChildProbeTexts.NameOnCreate);
            form.Field(command => command.Tags).Component<ChildProbeTagsInput>();
        });
    }
}

// ---- A root with an IReverseOf pair and a link to another page ----

internal sealed record PublishProbeId(Guid Value);

internal sealed class PublishProbe : AggregateRoot<PublishProbeId>;

public static class PublishProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "PublishProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Publish probe");

    public static TextDefinition Title { get; } = Category.Text("Title", "Publish probes");

    public static TextDefinition Publish { get; } = Category.Text("Publish", "Publish");

    public static TextDefinition Unpublish { get; } = Category.Text("Unpublish", "Unpublish");

    public static TextDefinition Translations { get; } = Category.Text("Translations", "Translations");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");

    public static FieldText Published { get; } = Category.Field(nameof(Published), "Published");
}

internal sealed class PublishProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<PublishProbe>
{
    public void Configure(AggregateFeatureBuilder<PublishProbe> builder) =>
        builder.Texts(PublishProbeTexts.Category).Named(PublishProbeTexts.Singular);
}

internal sealed record PublishProbeResponse(Guid Id, string Name, bool Published);

internal sealed record GetPublishProbeQuery(PublishProbeId Id) : IQuery<PublishProbeResponse>, IGetOneQuery<PublishProbe, PublishProbeId>;

/// <summary>A row of a different type from the GetOne response: a list offers neither command of the pair.</summary>
internal sealed record PublishProbeListItem(Guid Id, string Name, bool Published);

internal sealed record ListPublishProbesQuery : ListQuery<PublishProbeListItem>, IListOf<PublishProbe>
{
    public ListPublishProbesQuery(Paggination paggination)
        : base(paggination)
    {
    }
}

internal sealed record PublishProbeCommand(PublishProbeId Id) : ICommand, ITransitionCommand<PublishProbe, PublishProbeId>;

internal sealed record UnpublishProbeCommand(PublishProbeId Id) : ICommand, ITransitionCommand<PublishProbe, PublishProbeId>, IReverseOf<PublishProbeCommand>;

/// <summary>Publish declares when it applies; Unpublish, its reverse, applies exactly when it does not. One link.</summary>
internal sealed class PublishProbeViewConfiguration : IAggregateViewConfiguration<PublishProbe>
{
    public void Configure(AggregateViewBuilder<PublishProbe> view)
    {
        view.Title(PublishProbeTexts.Title)
            .Routes("/tst/publish-probes", id => $"/tst/publish-probes/{id}")
            .Link(PublishProbeTexts.Translations, MudBlazor.Icons.Material.Outlined.Translate, id => $"/tst/publish-probes/{id}/translations");

        view.Command<PublishProbeCommand>().Label(PublishProbeTexts.Publish).Kind(SerginActionKind.Primary)
            .AppliesWhen<PublishProbeResponse>(record => !record.Published);
        view.Command<UnpublishProbeCommand>().Label(PublishProbeTexts.Unpublish);
    }
}

/// <summary>Refusal: a pair with AppliesWhen on neither command.</summary>
internal sealed class PairWithoutAppliesWhenViewConfiguration : IAggregateViewConfiguration<PublishProbe>
{
    public void Configure(AggregateViewBuilder<PublishProbe> view)
    {
        view.Command<PublishProbeCommand>().Label(PublishProbeTexts.Publish);
        view.Command<UnpublishProbeCommand>().Label(PublishProbeTexts.Unpublish);
    }
}

/// <summary>Refusal: a pair with AppliesWhen on both commands.</summary>
internal sealed class PairAppliesWhenOnBothViewConfiguration : IAggregateViewConfiguration<PublishProbe>
{
    public void Configure(AggregateViewBuilder<PublishProbe> view)
    {
        view.Command<PublishProbeCommand>().Label(PublishProbeTexts.Publish).AppliesWhen<PublishProbeResponse>(record => !record.Published);
        view.Command<UnpublishProbeCommand>().Label(PublishProbeTexts.Unpublish).AppliesWhen<PublishProbeResponse>(record => record.Published);
    }
}

/// <summary>Refusal: AppliesWhen reads a record none of the command's views holds.</summary>
internal sealed class AppliesWhenUnknownRecordViewConfiguration : IAggregateViewConfiguration<PublishProbe>
{
    public void Configure(AggregateViewBuilder<PublishProbe> view)
    {
        view.Command<PublishProbeCommand>().Label(PublishProbeTexts.Publish).AppliesWhen<ViewProbeResponse>(record => record.Hits > 0);
        view.Command<UnpublishProbeCommand>().Label(PublishProbeTexts.Unpublish);
    }
}

/// <summary>Refusal: a link to a page no routable component declares.</summary>
internal sealed class LinkToUnknownRouteViewConfiguration : IAggregateViewConfiguration<PublishProbe>
{
    public void Configure(AggregateViewBuilder<PublishProbe> view)
    {
        view.Link(PublishProbeTexts.Translations, MudBlazor.Icons.Material.Outlined.Translate, id => $"/tst/publish-probes/{id}/nowhere");
        view.Command<PublishProbeCommand>().Label(PublishProbeTexts.Publish).AppliesWhen<PublishProbeResponse>(record => !record.Published);
        view.Command<UnpublishProbeCommand>().Label(PublishProbeTexts.Unpublish);
    }
}

// ---- A root listed under a parent record (the view probe), its list body a slot ----

internal sealed record ViewProbeNoteId(Guid Value);

internal sealed class ViewProbeNote : AggregateRoot<ViewProbeNoteId>;

public static class ViewProbeNoteTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "ViewProbeNotes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "View probe note");

    public static TextDefinition Title { get; } = Category.Text("Title", "Probe notes");

    public static FieldText Text { get; } = Category.Field(nameof(Text), "Text");
}

internal sealed class ViewProbeNoteAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ViewProbeNote>
{
    public void Configure(AggregateFeatureBuilder<ViewProbeNote> builder) =>
        builder.Texts(ViewProbeNoteTexts.Category).Named(ViewProbeNoteTexts.Singular);
}

internal sealed record ViewProbeNoteListItem(Guid Id, string Text);

/// <summary>The notes of one view probe: the parent's id comes first, as a parented list query takes it.</summary>
internal sealed record ListViewProbeNotesQuery : ListQuery<ViewProbeNoteListItem>, IListOf<ViewProbeNote>, IUnderParent<ViewProbe, ViewProbeId>
{
    public ListViewProbeNotesQuery(ViewProbeId parentId, Paggination paggination, Term? term = default, string? tag = default, int limit = 7, DateTime since = default, Guid marker = default)
        : base(paggination, term)
    {
        ParentId = parentId;
        Tag = tag;
        Limit = limit;
        Since = since;
        Marker = marker;
    }

    public ViewProbeId ParentId { get; init; }

    /// <summary>A filter of the query's own, optional: a generated list sends its default.</summary>
    public string? Tag { get; init; }

    /// <summary>An optional value type with a declared default: a generated list sends 7.</summary>
    public int Limit { get; init; }

    /// <summary>Optional structs declared "= default", whose DefaultValue reads null: a generated list sends their default.</summary>
    public DateTime Since { get; init; }

    public Guid Marker { get; init; }
}

/// <summary>Listed under its probe, the table replaced by <see cref="ViewProbeNoteListSlot"/>.</summary>
internal sealed class ViewProbeNoteViewConfiguration : IAggregateViewConfiguration<ViewProbeNote>
{
    public void Configure(AggregateViewBuilder<ViewProbeNote> view) =>
        view.Title(ViewProbeNoteTexts.Title)
            .ListUnder<ViewProbe>(probeId => $"/tst/view-probes/{probeId}/notes")
            .Slot<ViewProbeNoteListSlot>(SerginViewSlot.ListBody);
}

// ---- Another root with a child: what pickers and filters point at ----

internal sealed record ViewOwnerId(Guid Value);

internal sealed class ViewOwner : AggregateRoot<ViewOwnerId>;

internal sealed record ViewPartId(Guid Value);

internal sealed class ViewPart : Entity<ViewPartId>;

internal sealed record ViewOwnerResponse(Guid Id);

internal sealed record GetViewOwnerQuery(ViewOwnerId Id) : IQuery<ViewOwnerResponse>, IGetOneQuery<ViewOwner, ViewOwnerId>;

internal sealed record ViewOwnerListItem(Guid Id);

/// <summary>What makes ViewOwner pickable: its options come from this list.</summary>
internal sealed record ListViewOwnersQuery : ListQuery<ViewOwnerListItem>, IListOf<ViewOwner>
{
    public ListViewOwnersQuery(Paggination paggination)
        : base(paggination)
    {
    }
}

internal sealed record ViewPartListItem(Guid Id);

/// <summary>What makes ViewPart pickable under a ViewOwner: a list query the generated picker can build and read.</summary>
internal sealed record ListViewPartsQuery : ListQuery<ViewPartListItem>, IChildListOf<ViewOwner, ViewOwnerId, ViewPart>
{
    public ListViewPartsQuery(ViewOwnerId rootId, Paggination paggination)
        : base(paggination) => RootId = rootId;

    public ViewOwnerId RootId { get; }
}

internal sealed record RenameViewOwnerCommand(ViewOwnerId Id) : ICommand, IUpdateCommand<ViewOwner, ViewOwnerId>;

// ---- A root whose form holds a child entity's id ----

internal sealed record PartHolderId(Guid Value);

internal sealed class PartHolder : AggregateRoot<PartHolderId>;

public static class PartHolderTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "PartHolders");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Part holder");

    public static FieldText PartId { get; } = Category.Field(nameof(PartId), "Part");

    /// <summary>The part picker's parent select: a ChildPicker's parent is labelled by the &lt;Parent&gt;Id field.</summary>
    public static FieldText ViewOwnerId { get; } = Category.Field(nameof(ViewOwnerId), "Owner");
}

internal sealed class PartHolderAggregateFeatureConfiguration : IAggregateFeatureConfiguration<PartHolder>
{
    public void Configure(AggregateFeatureBuilder<PartHolder> builder) =>
        builder.Texts(PartHolderTexts.Category).Named(PartHolderTexts.Singular);
}

internal sealed record PartHolderResponse(Guid Id, Guid OwnerId);

internal sealed record CreatePartHolderCommand(ViewPartId PartId) : ICommand, ICreateCommand<PartHolder, PartHolderId>;

/// <summary>Refusal 8: a child entity's id with no ChildPicker.</summary>
internal sealed class PartHolderWithoutPickerViewConfiguration : IAggregateViewConfiguration<PartHolder>
{
    public void Configure(AggregateViewBuilder<PartHolder> view)
    {
    }
}

internal sealed class PartHolderWithPickerViewConfiguration : IAggregateViewConfiguration<PartHolder>
{
    public void Configure(AggregateViewBuilder<PartHolder> view) =>
        view.Form<CreatePartHolderCommand>(form =>
            form.ChildPicker<ViewOwner, PartHolderResponse>(command => command.PartId, record => record.OwnerId));
}

// ---- A root with routes and no queries ----

internal sealed record QuerylessProbeId(Guid Value);

internal sealed class QuerylessProbe : AggregateRoot<QuerylessProbeId>;

public static class QuerylessProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "QuerylessProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Queryless probe");
}

internal sealed class QuerylessProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<QuerylessProbe>
{
    public void Configure(AggregateFeatureBuilder<QuerylessProbe> builder) =>
        builder.Texts(QuerylessProbeTexts.Category).Named(QuerylessProbeTexts.Singular);
}

internal sealed record DeleteQuerylessProbeCommand(QuerylessProbeId Id) : ICommand, IDeleteCommand<QuerylessProbe, QuerylessProbeId>;

/// <summary>Refusal 9.</summary>
internal sealed class QuerylessProbeViewConfiguration : IAggregateViewConfiguration<QuerylessProbe>
{
    public void Configure(AggregateViewBuilder<QuerylessProbe> view) =>
        view.Routes("/tst/queryless-probes", id => $"/tst/queryless-probes/{id}");
}

// ---- Broken probe configurations: each is fed only to the test that needs it ----

/// <summary>Refusal 1, beside <see cref="ViewProbeViewConfiguration"/>.</summary>
internal sealed class SecondViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view) => view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
}

/// <summary>Refusal 2.</summary>
internal sealed class ArgumentViewProbeViewConfiguration(TextDefinition title) : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view) => view.Title(title);
}

/// <summary>Refusal 3: a command typed to another root.</summary>
internal sealed class ForeignCommandViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
        view.Command<RenameViewOwnerCommand>().Label(ViewProbeTexts.Run);
    }
}

/// <summary>Refusal 4: a transition with no label.</summary>
internal sealed class UnlabelledViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
    }
}

/// <summary>A hidden task still declares its label: the task pages name its runs by it.</summary>
internal sealed class HiddenRunViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view) => view.Command<RunViewProbeCommand>().Hidden().Label(ViewProbeTexts.Run);
}

/// <summary>Refusal 5: another root's response.</summary>
internal sealed class WrongDetailViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
        view.Detail<ViewOwnerResponse>(detail => detail.Field(record => record.Id));
    }
}

/// <summary>Refusal 5, for the list.</summary>
internal sealed class WrongListViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
        view.List<ViewProbeResponse>(list => list.Field(item => item.Name));
    }
}

/// <summary>Refusal 6: a field override that is not a property of the record.</summary>
internal sealed class UnknownFieldViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
        view.Detail<ViewProbeResponse>(detail => detail.Field(record => record.Name.Value.Length));
    }
}

/// <summary>A field override that hides a labelled field.</summary>
internal sealed class HiddenNameViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
        view.Detail<ViewProbeResponse>(detail => detail.Field(record => record.Name).Hidden());
    }
}

/// <summary>Refusal 7: a route the probe page declares (detail) beside one nothing declares (list).</summary>
internal sealed class UnroutedViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Routes("/tst/nowhere", id => $"/tst/probes/{id}");
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
    }
}

/// <summary>Filter() naming a field the list does not have.</summary>
internal sealed class UnknownFilterViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
        view.List<ViewProbeListItem>(list => list.Filter("gadgetId", typeof(MudBlazor.MudText)));
    }
}

// ---- A root whose only requests are a child entity's: the good child probe ----

internal sealed record ChildHostId(Guid Value);

internal sealed class ChildHost : AggregateRoot<ChildHostId>;

internal sealed record ViewProbeChildId(Guid Value);

internal sealed record ViewProbeChildName(string Value);

internal sealed class ViewProbeChild : Entity<ViewProbeChildId>;

internal static class ChildHostPermissions
{
    public static PermissionDefinition Update { get; } = PermissionDefinition.Create("permission.tst.child-hosts.update", "Change child hosts");
}

public static class ChildHostTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "ChildHosts");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Child host");
}

public static class ViewProbeChildTexts
{
    public static TextCategory Category { get; } = ChildHostTexts.Category.Child("Children");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Probe child");

    public static TextDefinition Title { get; } = Category.Text("Title", "Probe children");

    public static TextDefinition Add { get; } = Category.Text("Add", "Add child");

    public static TextDefinition Empty { get; } = Category.Text("Empty", "No children yet.");

    public static TextDefinition UsesColumn { get; } = Category.Text("UsesColumn", "Uses");

    public static TextDefinition UsesFormat { get; } = Category.Text("UsesFormat", "{Count} uses");

    public static TextDefinition InUse { get; } = Category.Text("InUse", "In use");

    public static TextDefinition NewTitle { get; } = Category.Text("NewTitle", "New child");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");
}

internal sealed class ChildHostAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ChildHost>
{
    public void Configure(AggregateFeatureBuilder<ChildHost> builder) =>
        builder.Versioned()
            .Permissions(ChildHostPermissions.Update)
            .Texts(ChildHostTexts.Category)
            .Named(ChildHostTexts.Singular);
}

internal sealed record ViewProbeChildResponse(Guid Id, string Name);

internal sealed record GetViewProbeChildQuery(ChildHostId RootId, ViewProbeChildId Id)
    : IQuery<ViewProbeChildResponse>, IChildGetOneQuery<ChildHost, ChildHostId, ViewProbeChild, ViewProbeChildId>;

internal sealed record ViewProbeChildListItem(Guid Id, string Name, int Uses);

internal sealed record ListViewProbeChildrenQuery : ListQuery<ViewProbeChildListItem>, IChildListOf<ChildHost, ChildHostId, ViewProbeChild>
{
    public ListViewProbeChildrenQuery(ChildHostId rootId, Paggination paggination)
        : base(paggination) => RootId = rootId;

    public ChildHostId RootId { get; }
}

internal sealed record AddViewProbeChildCommand(ChildHostId RootId, ViewProbeChildName Name)
    : ICommand, IAddChildCommand<ChildHost, ChildHostId, ViewProbeChild, ViewProbeChildId>;

internal sealed record RemoveViewProbeChildCommand(ChildHostId RootId, ViewProbeChildId Id)
    : ICommand, IRemoveChildCommand<ChildHost, ChildHostId, ViewProbeChild, ViewProbeChildId>, ISelectable;

internal sealed record RenameViewProbeChildCommand(ChildHostId RootId, ViewProbeChildId Id, ViewProbeChildName Name)
    : ICommand, ISetPropertyCommand<ChildHost, ChildHostId, ViewProbeChild, ViewProbeChildId>;

internal sealed class GetViewProbeChildQueryConfiguration : ICommandConfiguration<GetViewProbeChildQuery>
{
    public void Configure(CommandConfigurationBuilder<GetViewProbeChildQuery> builder) => builder.Texts(ViewProbeChildTexts.Category);
}

internal sealed class ListViewProbeChildrenQueryConfiguration : ICommandConfiguration<ListViewProbeChildrenQuery>
{
    public void Configure(CommandConfigurationBuilder<ListViewProbeChildrenQuery> builder) => builder.Texts(ViewProbeChildTexts.Category);
}

internal sealed class AddViewProbeChildCommandConfiguration : ICommandConfiguration<AddViewProbeChildCommand>
{
    public void Configure(CommandConfigurationBuilder<AddViewProbeChildCommand> builder) =>
        builder.RequirePermissions(ChildHostPermissions.Update).Texts(ViewProbeChildTexts.Category);
}

internal sealed class RemoveViewProbeChildCommandConfiguration : ICommandConfiguration<RemoveViewProbeChildCommand>
{
    public void Configure(CommandConfigurationBuilder<RemoveViewProbeChildCommand> builder) =>
        builder.RequirePermissions(ChildHostPermissions.Update).Texts(ViewProbeChildTexts.Category);
}

internal sealed class RenameViewProbeChildCommandConfiguration : ICommandConfiguration<RenameViewProbeChildCommand>
{
    public void Configure(CommandConfigurationBuilder<RenameViewProbeChildCommand> builder) =>
        builder.RequirePermissions(ChildHostPermissions.Update).Texts(ViewProbeChildTexts.Category);
}

/// <summary>The valid child configuration the broken ones in <c>BrokenChildViews</c> each spoil in one way.</summary>
internal sealed class ChildHostViewConfiguration : IAggregateViewConfiguration<ChildHost>
{
    public void Configure(AggregateViewBuilder<ChildHost> view) =>
        view.Child<ViewProbeChild>(child =>
        {
            child.Named(ViewProbeChildTexts.Singular).Title(ViewProbeChildTexts.Title)
                .Routes(
                    detail: (hostId, id) => $"/tst/child-hosts/{hostId}/children/{id}",
                    create: hostId => $"/tst/child-hosts/{hostId}/children/new",
                    edit: (hostId, id) => $"/tst/child-hosts/{hostId}/children/{id}/edit");

            child.Command<AddViewProbeChildCommand>().Label(ViewProbeChildTexts.Add);
            child.Command<RenameViewProbeChildCommand>().Label(CommonTexts.Rename).Edit(SerginEditMode.Page);
            child.Command<RemoveViewProbeChildCommand>().DisabledWhen<ViewProbeChildListItem>(x => x.Uses > 0, ViewProbeChildTexts.InUse);

            child.List<ViewProbeChildListItem>(list =>
            {
                list.Title(x => x.Name).Empty(ViewProbeChildTexts.Empty);
                list.Field(x => x.Uses).Label(ViewProbeChildTexts.UsesColumn).Format(ViewProbeChildTexts.UsesFormat, "Count");
            });
            child.Detail<ViewProbeChildResponse>(detail => detail.Title(x => x.Name));
            child.Form<AddViewProbeChildCommand>(form => form.Title(ViewProbeChildTexts.NewTitle));
        });
}

/// <summary>The registry every view test builds against: the probe types above, in one test catalog.</summary>
internal static class AggregateViewTestRegistry
{
    private static readonly Type[] aggregateConfigurationTypes =
    [
        typeof(ViewProbeAggregateFeatureConfiguration), typeof(PartHolderAggregateFeatureConfiguration),
        typeof(QuerylessProbeAggregateFeatureConfiguration), typeof(FilterProbeAggregateFeatureConfiguration),
        typeof(UnlistedProbeAggregateFeatureConfiguration), typeof(NoteProbeAggregateFeatureConfiguration),
        typeof(BadQueryProbeAggregateFeatureConfiguration), typeof(PlainProbeAggregateFeatureConfiguration),
        typeof(EditScheduledProbeAggregateFeatureConfiguration), typeof(CtorProbeAggregateFeatureConfiguration),
        typeof(BadOverviewProbeAggregateFeatureConfiguration), typeof(ChildHostAggregateFeatureConfiguration),
        typeof(BareChildHostAggregateFeatureConfiguration), typeof(SetProbeAggregateFeatureConfiguration),
        typeof(EnumGapProbeAggregateFeatureConfiguration), typeof(EditProbeAggregateFeatureConfiguration),
        typeof(PairSetProbeAggregateFeatureConfiguration), typeof(PublishProbeAggregateFeatureConfiguration),
        typeof(ViewProbeNoteAggregateFeatureConfiguration), typeof(ConfirmProbeAggregateFeatureConfiguration),
        typeof(ParentProbeAggregateFeatureConfiguration), typeof(ChildProbeAggregateFeatureConfiguration),
        .. HardenedGuardTypes.AggregateConfigurations, .. ConfirmGuardTypes.AggregateConfigurations, .. BelongsToGuardTypes.AggregateConfigurations,
        .. MoveGuardTypes.AggregateConfigurations,
    ];

    private static readonly Type[] requestAndConfigurationTypes =
    [
        .. aggregateConfigurationTypes, typeof(RunViewProbeCommandConfiguration),
        typeof(GetViewProbeQuery), typeof(GetViewProbeOverviewQuery), typeof(GetViewProbeAuditQuery), typeof(ListViewProbesQuery), typeof(CreateViewProbeCommand), typeof(RunViewProbeCommand),
        typeof(DeleteViewProbeCommand), typeof(GetViewOwnerQuery), typeof(ListViewPartsQuery), typeof(RenameViewOwnerCommand),
        typeof(CreatePartHolderCommand), typeof(DeleteQuerylessProbeCommand), typeof(RunWithNoteNoteProbeCommand), typeof(GetBadQueryProbeQuery), typeof(ListFilterProbesQuery),
        typeof(ListViewOwnersQuery), typeof(ListUnlistedProbesQuery), typeof(CreateUnlistedProbeCommand), typeof(GetUnlistedThingQuery),
        typeof(GetPlainProbeQuery), typeof(ListPlainProbesQuery), typeof(UpdatePlainProbeCommand),
        typeof(UpdateEditScheduledProbeCommand), typeof(UpdateEditScheduledProbeCommandConfiguration), typeof(CreateCtorProbeCommand),
        typeof(GetBadOverviewProbeOverviewQuery), typeof(GetViewProbeChildQuery), typeof(GetViewProbeChildQueryConfiguration),
        typeof(ListViewProbeChildrenQuery), typeof(ListViewProbeChildrenQueryConfiguration), typeof(AddViewProbeChildCommand),
        typeof(AddViewProbeChildCommandConfiguration), typeof(RemoveViewProbeChildCommand), typeof(RemoveViewProbeChildCommandConfiguration),
        typeof(RenameViewProbeChildCommand), typeof(RenameViewProbeChildCommandConfiguration), typeof(ListBareChildrenQuery),
        typeof(ListBareChildrenQueryConfiguration),
        typeof(RenameSetProbeCommand), typeof(RenameSetProbeCommandConfiguration), typeof(GetEnumGapProbeQuery),
        typeof(GetSetProbeQuery), typeof(SetPairSetProbeCommand),
        typeof(GetEditProbeQuery), typeof(RenameProbeCommand), typeof(RenameProbeCommandConfiguration), typeof(SetProbeColorCommand),
        typeof(SetProbeColorCommandConfiguration), typeof(RetitleProbeCommand), typeof(RetitleProbeCommandConfiguration),
        typeof(GetPublishProbeQuery), typeof(ListPublishProbesQuery), typeof(PublishProbeCommand), typeof(UnpublishProbeCommand),
        typeof(ListViewProbeNotesQuery), typeof(GetConfirmProbeQuery), typeof(ListConfirmProbesQuery), typeof(ArchiveConfirmProbeCommand), typeof(ArchiveConfirmProbeCommandConfiguration),
        typeof(RetitleConfirmProbeCommand), typeof(RetitleConfirmProbeCommandConfiguration), typeof(DeleteConfirmProbeCommand),
        typeof(DeleteConfirmProbeCommandConfiguration), typeof(GetParentProbeQuery), typeof(GetParentProbeTreeQuery), typeof(CreateParentProbeCommand),
        typeof(CreateParentProbeCommandConfiguration), typeof(DeleteParentProbeCommand), typeof(GetChildProbeQuery), typeof(CreateChildProbeCommand),
        typeof(DeleteChildProbeCommand), typeof(MoveParentProbeCommand), typeof(MoveParentProbeCommandConfiguration), typeof(GetParentProbeTagsQuery),
        typeof(AddParentProbeTagCommand), .. HardenedGuardTypes.Requests, .. ConfirmGuardTypes.Requests, .. BelongsToGuardTypes.Requests,
        .. MoveGuardTypes.Requests,
    ];

    public static AggregateViewRegistry Build(params Type[] viewConfigurations) =>
        AggregateViewRegistry.Build(
            [AggregateViewSource.FromTypes("tst", viewConfigurations)],
            CommandConfigurationRegistry.FromConfigurationTypes(requestAndConfigurationTypes),
            AggregateFeatureRegistry.FromConfigurationTypes(aggregateConfigurationTypes),
            TextCatalog.FromSources(
            [
                TextSource.Common,
                TextSource.FromTypes("Tst", TextOrigin.Ui, [typeof(ViewProbeTexts), typeof(PartHolderTexts), typeof(QuerylessProbeTexts),
                    typeof(FilterProbeTexts), typeof(UnlistedProbeTexts), typeof(NoteProbeTexts), typeof(BadQueryProbeTexts),
                    typeof(PlainProbeTexts), typeof(EditScheduledProbeTexts), typeof(CtorProbeTexts), typeof(BadOverviewProbeTexts),
                    typeof(ChildHostTexts), typeof(ViewProbeChildTexts), typeof(BareChildHostTexts), typeof(SetProbeTexts), typeof(EnumGapProbeTexts),
                    typeof(EditProbeTexts), typeof(PairSetProbeTexts), typeof(PublishProbeTexts), typeof(ViewProbeNoteTexts), typeof(ConfirmProbeTexts),
                    typeof(ParentProbeTexts), typeof(ChildProbeTexts), .. HardenedGuardTypes.Texts, .. ConfirmGuardTypes.Texts, .. BelongsToGuardTypes.Texts,
                    .. MoveGuardTypes.Texts]),
            ]));
}

// ---- Refusal: a transition that is not id-only ----

internal sealed record NoteProbeId(Guid Value);

internal sealed class NoteProbe : AggregateRoot<NoteProbeId>;

public static class NoteProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "NoteProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Note probe");
}

internal sealed class NoteProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<NoteProbe>
{
    public void Configure(AggregateFeatureBuilder<NoteProbe> builder) =>
        builder.Texts(NoteProbeTexts.Category).Named(NoteProbeTexts.Singular);
}

internal sealed record RunWithNoteNoteProbeCommand(NoteProbeId Id, string Note) : ICommand, ITransitionCommand<NoteProbe, NoteProbeId>;

internal sealed class RunWithNoteViewProbeViewConfiguration : IAggregateViewConfiguration<NoteProbe>
{
    public void Configure(AggregateViewBuilder<NoteProbe> view) =>
        view.Command<RunWithNoteNoteProbeCommand>().Label(ViewProbeTexts.Run);
}

// ---- Refusal: a GetOne, overview or audit query whose constructor does not fit ----

internal sealed record BadQueryProbeId(Guid Value);

internal sealed class BadQueryProbe : AggregateRoot<BadQueryProbeId>;

public static class BadQueryProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "BadQueryProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Bad query probe");
}

internal sealed class BadQueryProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<BadQueryProbe>
{
    public void Configure(AggregateFeatureBuilder<BadQueryProbe> builder) =>
        builder.Texts(BadQueryProbeTexts.Category).Named(BadQueryProbeTexts.Singular);
}

internal sealed record BadQueryProbeResponse(Guid Id);

internal sealed record GetBadQueryProbeQuery(BadQueryProbeId Id, string Extra) : IQuery<BadQueryProbeResponse>, IGetOneQuery<BadQueryProbe, BadQueryProbeId>;

internal sealed class BadQueryProbeViewConfiguration : IAggregateViewConfiguration<BadQueryProbe>
{
    public void Configure(AggregateViewBuilder<BadQueryProbe> view)
    {
    }
}

// ---- Refusals: routes promising a form with no command behind it ----

/// <summary>A create route on a root with no create command.</summary>
internal sealed class CreateRouteWithoutCommandViewConfiguration : IAggregateViewConfiguration<PlainProbe>
{
    public void Configure(AggregateViewBuilder<PlainProbe> view) =>
        view.Routes("/tst/plain-probes", id => $"/tst/plain-probes/{id}", create: "/tst/plain-probes/new");
}

/// <summary>An edit route on a root with no update command.</summary>
internal sealed class EditRouteWithoutUpdateViewProbeViewConfiguration : IAggregateViewConfiguration<ViewProbe>
{
    public void Configure(AggregateViewBuilder<ViewProbe> view)
    {
        view.Routes("/tst/view-probes", id => $"/tst/view-probes/{id}", edit: id => $"/tst/view-probes/{id}/edit");
        view.Command<RunViewProbeCommand>().Label(ViewProbeTexts.Run);
    }
}

// ---- Refusals: a task argument no form can build (Name is NotShown and has no default), and a Page-mode task with no route ----

internal sealed record EditScheduledProbeId(Guid Value);

internal sealed record EditScheduledProbeName(string Value);

internal sealed class EditScheduledProbe : AggregateRoot<EditScheduledProbeId>;

public static class EditScheduledProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "EditScheduledProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Edit-scheduled probe");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");
}

internal sealed class EditScheduledProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<EditScheduledProbe>
{
    public void Configure(AggregateFeatureBuilder<EditScheduledProbe> builder) =>
        builder.Texts(EditScheduledProbeTexts.Category).Named(EditScheduledProbeTexts.Singular);
}

internal sealed record UpdateEditScheduledProbeCommand(EditScheduledProbeId Id, EditScheduledProbeName Name)
    : ITaskCommand<EditScheduledProbe, EditScheduledProbeId>;

internal sealed class UpdateEditScheduledProbeCommandConfiguration : ICommandConfiguration<UpdateEditScheduledProbeCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateEditScheduledProbeCommand> builder) =>
        builder.NotShown(command => command.Name).Task(task => task.Schedulable());
}

internal sealed class EditScheduledProbeViewConfiguration : IAggregateViewConfiguration<EditScheduledProbe>
{
    // A task has no default label, so it declares one.
    public void Configure(AggregateViewBuilder<EditScheduledProbe> view) =>
        view.Command<UpdateEditScheduledProbeCommand>().Label(EditScheduledProbeTexts.Singular);
}

// The task hidden with no label: the task pages would name its runs by the root's singular, so it is refused.
internal sealed class HiddenUnlabelledEditScheduledProbeViewConfiguration : IAggregateViewConfiguration<EditScheduledProbe>
{
    public void Configure(AggregateViewBuilder<EditScheduledProbe> view) => view.Command<UpdateEditScheduledProbeCommand>().Hidden();
}

// The task hidden with a label: accepted, and its form is never built, so its argument needs no default.
internal sealed class HiddenLabelledEditScheduledProbeViewConfiguration : IAggregateViewConfiguration<EditScheduledProbe>
{
    public void Configure(AggregateViewBuilder<EditScheduledProbe> view) =>
        view.Command<UpdateEditScheduledProbeCommand>().Hidden().Label(EditScheduledProbeTexts.Singular);
}

// The same task offered on a form page, with no PageRoute(...): the route is checked before the arguments, so this is
// the refusal it raises.
internal sealed class PageModeEditScheduledProbeViewConfiguration : IAggregateViewConfiguration<EditScheduledProbe>
{
    public void Configure(AggregateViewBuilder<EditScheduledProbe> view) =>
        view.Command<UpdateEditScheduledProbeCommand>().Label(EditScheduledProbeTexts.Singular).Edit(SerginEditMode.Page);
}

// ---- Refusal: a form command with no public constructor ----

internal sealed record CtorProbeId(Guid Value);

internal sealed record CtorProbeName(string Value);

internal sealed class CtorProbe : AggregateRoot<CtorProbeId>;

public static class CtorProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "CtorProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Constructor probe");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");
}

internal sealed class CtorProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<CtorProbe>
{
    public void Configure(AggregateFeatureBuilder<CtorProbe> builder) =>
        builder.Texts(CtorProbeTexts.Category).Named(CtorProbeTexts.Singular);
}

/// <summary>Its only constructor is internal, so a generated form has none to build it with.</summary>
internal sealed record CreateCtorProbeCommand : ICommand, ICreateCommand<CtorProbe, CtorProbeId>
{
    internal CreateCtorProbeCommand(CtorProbeName name) => Name = name;

    public CtorProbeName Name { get; }
}

internal sealed class CtorProbeViewConfiguration : IAggregateViewConfiguration<CtorProbe>
{
    public void Configure(AggregateViewBuilder<CtorProbe> view)
    {
    }
}

// ---- Refusal: a shown enum field with a member that has no value text ----

internal sealed record EnumGapProbeId(Guid Value);

internal sealed class EnumGapProbe : AggregateRoot<EnumGapProbeId>;

public static class EnumGapProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "EnumGapProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Enum gap probe");

    public static FieldText Status { get; } = Category.Field(nameof(Status), "Status");

    /// <summary>Declares the first member only.</summary>
    public static EnumTexts<ProbeEnum> StatusValues { get; } = Category.Values((ProbeEnum.First, "Primary value", null));
}

internal sealed class EnumGapProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<EnumGapProbe>
{
    public void Configure(AggregateFeatureBuilder<EnumGapProbe> builder) =>
        builder.Texts(EnumGapProbeTexts.Category).Named(EnumGapProbeTexts.Singular);
}

internal sealed record EnumGapProbeResponse(Guid Id, ProbeEnum Status);

internal sealed record GetEnumGapProbeQuery(EnumGapProbeId Id) : IQuery<EnumGapProbeResponse>, IGetOneQuery<EnumGapProbe, EnumGapProbeId>;

internal sealed class EnumGapProbeViewConfiguration : IAggregateViewConfiguration<EnumGapProbe>
{
    public void Configure(AggregateViewBuilder<EnumGapProbe> view)
    {
    }
}
