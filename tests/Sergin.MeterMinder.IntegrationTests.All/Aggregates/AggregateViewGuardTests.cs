using Sergin.MeterMinder.IntegrationTests.All.Aggregates.BadOverviewTargets;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.BelongsToGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.BrokenChildViews;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.ConfirmGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.HardenedGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.MoveGuards;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.ParentedLists;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.UnlistedTargets;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.UnresolvedFilters;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates;

/// <summary>
/// Each view configuration mistake refuses the registry (or, for routes, the start guard), naming the configuration and
/// the offending type, property or route.
/// </summary>
public sealed class AggregateViewGuardTests
{
    [Fact]
    public void Guard_TwoConfigurationsForOneRoot_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ViewProbeViewConfiguration), typeof(SecondViewProbeViewConfiguration)),
            nameof(ViewProbeViewConfiguration), nameof(SecondViewProbeViewConfiguration), typeof(ViewProbe).FullName!);

    [Fact]
    public void Guard_ConfigurationWithoutParameterlessConstructor_Refuses() =>
        AssertRefused(() => AggregateViewTestRegistry.Build(typeof(ArgumentViewProbeViewConfiguration)), nameof(ArgumentViewProbeViewConfiguration));

    [Fact]
    public void Guard_CommandOfAnotherRoot_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ForeignCommandViewProbeViewConfiguration)),
            nameof(ForeignCommandViewProbeViewConfiguration), nameof(RenameViewOwnerCommand), nameof(ViewOwner));

    [Fact]
    public void Guard_TransitionWithoutLabel_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(UnlabelledViewProbeViewConfiguration)),
            nameof(UnlabelledViewProbeViewConfiguration), nameof(RunViewProbeCommand));

    [Fact]
    public void Guard_TransitionWhoseConstructorIsNotIdOnly_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(RunWithNoteViewProbeViewConfiguration)),
            nameof(RunWithNoteViewProbeViewConfiguration), nameof(RunWithNoteNoteProbeCommand), "id");

    [Fact]
    public void Guard_GetOneWhoseConstructorIsNotIdOnly_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(BadQueryProbeViewConfiguration)),
            nameof(BadQueryProbeViewConfiguration), nameof(GetBadQueryProbeQuery), "id");

    [Fact]
    public void Guard_EntityOverviewWhoseConstructorIsNotIdOnly_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(BadOverviewProbeViewConfiguration)),
            nameof(BadOverviewProbeViewConfiguration), nameof(GetBadOverviewProbeOverviewQuery), "id");

    [Fact]
    public void Guard_DetailOfAnotherResponse_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(WrongDetailViewProbeViewConfiguration)),
            nameof(WrongDetailViewProbeViewConfiguration), nameof(ViewOwnerResponse), nameof(ViewProbeResponse));

    [Fact]
    public void Guard_ListOfAnotherItem_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(WrongListViewProbeViewConfiguration)),
            nameof(WrongListViewProbeViewConfiguration), nameof(ViewProbeResponse), nameof(ViewProbeListItem));

    [Fact]
    public void Guard_FieldOverrideOnUnknownProperty_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(UnknownFieldViewProbeViewConfiguration)),
            nameof(UnknownFieldViewProbeViewConfiguration), nameof(ViewProbeResponse), "Length");

    [Fact]
    public void Guard_RouteNoComponentDeclares_Refuses()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(UnroutedViewProbeViewConfiguration));

        InvalidOperationException refused = AssertRefused(
            () => AggregateViewGuard.Ensure(registry, [typeof(AggregateViewGuardTests).Assembly]),
            nameof(UnroutedViewProbeViewConfiguration), "/tst/nowhere");

        // The detail route matches the probe page's /tst/probes/{Id:guid} template, so only the list route is named.
        Assert.DoesNotContain("/tst/probes/", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ChildIdFormFieldWithoutChildPicker_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(PartHolderWithoutPickerViewConfiguration)),
            nameof(PartHolderWithoutPickerViewConfiguration), nameof(CreatePartHolderCommand), nameof(CreatePartHolderCommand.PartId));

    [Fact]
    public void Guard_RoutesWithoutQueries_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(QuerylessProbeViewConfiguration)),
            nameof(QuerylessProbeViewConfiguration), $"IGetOneQuery<{nameof(QuerylessProbe)}");

    [Fact]
    public void Guard_FilterOnUnknownListField_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(UnknownFilterViewProbeViewConfiguration)),
            nameof(UnknownFilterViewProbeViewConfiguration), "gadgetId");

    [Fact]
    public void Guard_IdentifierFilterNamingNoTarget_RefusesWithoutAPicker()
    {
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(UnresolvedFilterViewConfiguration)),
            nameof(UnresolvedFilterViewConfiguration), "gadgetId");

        ListFilterView picked = AggregateViewTestRegistry.Build(typeof(PickedFilterViewConfiguration)).For<FilterProbe>().ListFilters.Single();
        Assert.Equal(typeof(MudBlazor.MudText), picked.Component);
    }

    [Fact]
    public void Guard_IdentifierFilterOnARootWithNoListQuery_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(UnlistedFilterViewConfiguration)),
            nameof(UnlistedFilterViewConfiguration), "unlistedThingId", "IListOf");

    [Fact]
    public void Guard_FormPickerOnARootWithNoListQuery_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(UnlistedPickerViewConfiguration)),
            nameof(UnlistedPickerViewConfiguration), nameof(CreateUnlistedProbeCommand), nameof(CreateUnlistedProbeCommand.ThingId),
            $"IListOf<{nameof(UnlistedThing)}>");

    [Fact]
    public void Refuses_TaskArgumentNoFormCanBuild() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(EditScheduledProbeViewConfiguration)),
            nameof(EditScheduledProbeViewConfiguration), nameof(UpdateEditScheduledProbeCommand), "NotShown",
            nameof(UpdateEditScheduledProbeCommand.Name), "no default");

    [Fact]
    public void Refuses_PageModeTaskWithoutPageRoute() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(PageModeEditScheduledProbeViewConfiguration)),
            nameof(PageModeEditScheduledProbeViewConfiguration), nameof(UpdateEditScheduledProbeCommand), "PageRoute");

    [Fact]
    public void Refuses_HiddenTaskWithoutLabel() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(HiddenUnlabelledEditScheduledProbeViewConfiguration)),
            nameof(HiddenUnlabelledEditScheduledProbeViewConfiguration), nameof(UpdateEditScheduledProbeCommand),
            "hidden", "no label");

    [Fact]
    public void Accepts_HiddenTaskWithLabel()
    {
        CommandView update = AggregateViewTestRegistry.Build(typeof(HiddenLabelledEditScheduledProbeViewConfiguration))
            .For<EditScheduledProbe>().Commands.Single(command => command.Request == typeof(UpdateEditScheduledProbeCommand));

        Assert.True(update.Hidden);
        Assert.Equal(EditScheduledProbeTexts.Singular, update.Label);
    }

    [Fact]
    public void Guard_CreateRouteWithoutCreateCommand_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(CreateRouteWithoutCommandViewConfiguration)),
            nameof(CreateRouteWithoutCommandViewConfiguration), $"ICreateCommand<{nameof(PlainProbe)}");

    [Fact]
    public void Guard_EditRouteWithoutUpdateCommand_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(EditRouteWithoutUpdateViewProbeViewConfiguration)),
            nameof(EditRouteWithoutUpdateViewProbeViewConfiguration), $"IUpdateCommand<{nameof(ViewProbe)}");

    [Fact]
    public void Guard_FormCommandWithoutPublicConstructor_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(CtorProbeViewConfiguration)),
            nameof(CtorProbeViewConfiguration), nameof(CreateCtorProbeCommand), "public constructor");

    [Fact]
    public void Guard_ChildWithoutName_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildWithoutNameViewConfiguration)),
            nameof(ChildWithoutNameViewConfiguration), nameof(ViewProbeChild), "Named");

    [Fact]
    public void Guard_ChildOfNoRequest_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(NotAChildViewConfiguration)),
            nameof(NotAChildViewConfiguration), nameof(ViewProbeChild), nameof(ViewProbe));

    [Fact]
    public void Guard_ChildCommandOfAnotherRoot_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildCommandOfAnotherRootViewConfiguration)),
            nameof(ChildCommandOfAnotherRootViewConfiguration), nameof(AddViewProbeChildCommand), typeof(ChildHost).FullName!);

    [Fact]
    public void Guard_ChildFieldOverrideOnUnknownProperty_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildUnknownFieldViewConfiguration)),
            nameof(ChildUnknownFieldViewConfiguration), nameof(ViewProbeChildResponse), "Length");

    [Fact]
    public void Guard_ChildSetPropertyWithoutPageMode_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildSetPropertyWithoutPageModeViewConfiguration)),
            nameof(ChildSetPropertyWithoutPageModeViewConfiguration), nameof(RenameViewProbeChildCommand), "Edit(SerginEditMode.Page)");

    [Fact]
    public void Guard_ChildPageModeWithoutEditRoute_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildPageModeWithoutEditRouteViewConfiguration)),
            nameof(ChildPageModeWithoutEditRouteViewConfiguration), nameof(RenameViewProbeChildCommand), "edit route");

    [Fact]
    public void Guard_ChildTwoPageModeCommands_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildTwoPageModeCommandsViewConfiguration)),
            nameof(ChildTwoPageModeCommandsViewConfiguration), nameof(RenameViewProbeChildCommand), nameof(RemoveViewProbeChildCommand));

    [Fact]
    public void Guard_ChildCreateRouteWithoutAddCommand_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildCreateRouteWithoutAddCommandViewConfiguration)),
            nameof(ChildCreateRouteWithoutAddCommandViewConfiguration), $"IAddChildCommand<{nameof(BareChildHost)}");

    [Fact]
    public void Guard_ChildDetailRouteWithoutQuery_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildDetailRouteWithoutQueryViewConfiguration)),
            nameof(ChildDetailRouteWithoutQueryViewConfiguration), $"IChildGetOneQuery<{nameof(BareChildHost)}");

    [Fact]
    public void Guard_DisabledWhenOnForeignRecord_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildDisabledWhenOnForeignRecordViewConfiguration)),
            nameof(ChildDisabledWhenOnForeignRecordViewConfiguration), nameof(RemoveViewProbeChildCommand), nameof(ViewProbeResponse));

    [Fact]
    public void Guard_RootSetPropertyPage_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(RootSetPropertyViewConfiguration)),
            nameof(RootSetPropertyViewConfiguration), nameof(RenameSetProbeCommand), nameof(SerginEditMode.Page));

    [Fact]
    public void Guard_RootSetPropertyNotIdAndOneValue_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(PairSetPropertyViewConfiguration)),
            nameof(PairSetPropertyViewConfiguration), nameof(SetPairSetProbeCommand), "(Id, value)");

    [Fact]
    public void Guard_InlineWithoutResponseProperty_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(InlineWithoutResponsePropertyViewConfiguration)),
            nameof(InlineWithoutResponsePropertyViewConfiguration), nameof(RenameSetProbeCommand), nameof(SetProbeResponse), "Name");

    [Fact]
    public void Guard_ChildRouteMissingAnId_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildRouteWithWrongIdViewConfiguration)),
            nameof(ChildRouteWithWrongIdViewConfiguration), nameof(ViewProbeChild), "detail", "both");

    [Fact]
    public void Guard_ChildListFilter_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildListFilterViewConfiguration)),
            nameof(ChildListFilterViewConfiguration), nameof(ViewProbeChild), "Filter(\"name\"");

    [Fact]
    public void Guard_ChildRouteNoComponentDeclares_Refuses()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(ChildHostViewConfiguration));

        AssertRefused(
            () => AggregateViewGuard.Ensure(registry, [typeof(AggregateViewGuardTests).Assembly]),
            nameof(ChildHostViewConfiguration), nameof(ViewProbeChild), "/tst/child-hosts/");
    }

    [Fact]
    public void Guard_DetailEnumFieldWithoutValueText_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(EnumGapProbeViewConfiguration)),
            nameof(EnumGapProbeViewConfiguration), $"{nameof(EnumGapProbeResponse)}.{nameof(EnumGapProbeResponse.Status)}", $"{nameof(ProbeEnum)}.{nameof(ProbeEnum.Second)}");

    [Fact]
    public void Guard_ReversePairWithoutAppliesWhen_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(PairWithoutAppliesWhenViewConfiguration)),
            nameof(PairWithoutAppliesWhenViewConfiguration), nameof(PublishProbeCommand), nameof(UnpublishProbeCommand), "neither");

    [Fact]
    public void Guard_ReversePairAppliesWhenOnBoth_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(PairAppliesWhenOnBothViewConfiguration)),
            nameof(PairAppliesWhenOnBothViewConfiguration), nameof(PublishProbeCommand), nameof(UnpublishProbeCommand), "both");

    [Fact]
    public void Guard_AppliesWhenOnUnknownRecord_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(AppliesWhenUnknownRecordViewConfiguration)),
            nameof(AppliesWhenUnknownRecordViewConfiguration), nameof(PublishProbeCommand), nameof(ViewProbeResponse), "AppliesWhen");

    [Fact]
    public void Guard_LinkToUnknownRoute_Refuses()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(LinkToUnknownRouteViewConfiguration));

        AssertRefused(
            () => AggregateViewGuard.Ensure(registry, [typeof(AggregateViewGuardTests).Assembly]),
            nameof(LinkToUnknownRouteViewConfiguration), "link", "/nowhere");
    }

    [Fact]
    public void Guard_ParentedListWithoutListUnder_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ViewProbeViewConfiguration), typeof(RoutedViewProbeNoteViewConfiguration)),
            nameof(RoutedViewProbeNoteViewConfiguration), nameof(ListViewProbeNotesQuery), "ListUnder<ViewProbe>");

    [Fact]
    public void Guard_ListUnderWrongParent_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ViewProbeViewConfiguration), typeof(WrongParentViewProbeNoteViewConfiguration)),
            nameof(WrongParentViewProbeNoteViewConfiguration), $"ListUnder<{nameof(ViewOwner)}>", nameof(ViewProbe));

    [Fact]
    public void Guard_ListUnderWithoutParentQuery_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ListUnderViewProbeViewConfiguration)),
            nameof(ListUnderViewProbeViewConfiguration), $"ListUnder<{nameof(ViewOwner)}>", nameof(ListViewProbesQuery));

    [Fact]
    public void Guard_ListUnderParentWithoutView_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ViewProbeNoteViewConfiguration)),
            nameof(ViewProbeNoteViewConfiguration), typeof(ViewProbe).FullName!, "view configuration");

    [Fact]
    public void Guard_InlineChoiceWhoseFieldIsHidden_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(InlineChoiceHiddenViewConfiguration)),
            nameof(InlineChoiceHiddenViewConfiguration), nameof(SetProbeColorCommand), "hidden");

    [Fact]
    public void Guard_InlineChoiceWhoseFieldsAreReplacedBySlot_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(InlineChoiceInSlotViewConfiguration)),
            nameof(InlineChoiceInSlotViewConfiguration), nameof(SetProbeColorCommand), nameof(SerginViewSlot.DetailFields));

    [Fact]
    public void Guard_AppliesWhenOnChildReversePair_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ChildPairWithAppliesWhenViewConfiguration)),
            nameof(ChildPairWithAppliesWhenViewConfiguration), nameof(ActivatePairChildCommand), nameof(PairChild), "AppliesWhen");

    [Fact]
    public void ChildReversePairWithoutAppliesWhen_Builds()
    {
        ChildViewModel child = AggregateViewTestRegistry.Build(typeof(ChildPairWithoutAppliesWhenViewConfiguration))
            .For<PairChildHost>().Children.Single();

        CommandView activate = child.Commands.Single(command => command.Request == typeof(ActivatePairChildCommand));
        CommandView deactivate = child.Commands.Single(command => command.Request == typeof(DeactivatePairChildCommand));

        // Both offered: neither is hidden, and neither carries a rule that would withhold it.
        Assert.All([activate, deactivate], command =>
        {
            Assert.False(command.Hidden);
            Assert.Null(command.AppliesWhen);
        });
    }

    [Fact]
    public void Guard_OverviewOnListUnderRoot_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ViewProbeViewConfiguration), typeof(OverviewNoteViewConfiguration)),
            nameof(OverviewNoteViewConfiguration), nameof(GetOverviewNotesOverviewQuery), "ListUnder<ViewProbe>");

    [Fact]
    public void Guard_DeleteWithHiddenExtraValue_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(HiddenValueProbeViewConfiguration)),
            nameof(HiddenValueProbeViewConfiguration), nameof(DeleteHiddenValueProbeCommand), nameof(DeleteHiddenValueProbeCommand.Cascade), "NotShown");

    [Fact]
    public void Guard_HiddenDeleteWithHiddenExtraValue_Builds()
    {
        AggregateViewModel model = AggregateViewTestRegistry.Build(typeof(HiddenDeleteViewConfiguration)).For<HiddenValueProbe>();

        CommandView delete = Assert.Single(model.Commands, command => command.Request == typeof(DeleteHiddenValueProbeCommand));
        Assert.True(delete.Hidden);
        Assert.Empty(delete.ConfirmFields);
    }

    [Fact]
    public void Guard_ConfirmOnACommandNoViewAsks_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ConfirmOnUpdateViewConfiguration)),
            nameof(ConfirmOnUpdateViewConfiguration), nameof(UpdatePlainProbeCommand), "Confirm");

    [Fact]
    public void Guard_ConfirmDeleteOnAnUpdate_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ConfirmDeleteOnUpdateViewConfiguration)),
            nameof(ConfirmDeleteOnUpdateViewConfiguration), nameof(UpdatePlainProbeCommand), "ConfirmDelete");

    [Fact]
    public void Guard_ConfirmDeleteOnATransition_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ConfirmDeleteOnTransitionViewConfiguration)),
            nameof(ConfirmDeleteOnTransitionViewConfiguration), nameof(ArchiveConfirmProbeCommand), "ConfirmDelete");

    [Fact]
    public void Guard_TreeRootListRoute_Accepted()
    {
        AggregateViewModel model = AggregateViewTestRegistry.Build(typeof(ParentProbeViewConfiguration)).For<ParentProbe>();

        // Read as a tree, not listed: the list route names the tree's page, which the trail and a delete use.
        Assert.Null(model.List);
        Assert.Equal(ParentProbeRoutes.List, model.Routes.List);
    }

    [Fact]
    public void Guard_ListRouteWithNeitherListNorTree_StillRefuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ListRouteWithoutListOrTreeViewConfiguration)),
            nameof(ListRouteWithoutListOrTreeViewConfiguration), $"IListOf<{nameof(EditProbe)}>", $"ITreeQuery<{nameof(EditProbe)}>");

    [Fact]
    public void Guard_BelongsTo_ParentWithoutDetailRoute_Refuses()
    {
        // The parent's configuration declares no routes.
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(BelongsToUnroutedParentViewConfiguration), typeof(EditProbeViewConfiguration)),
            nameof(BelongsToUnroutedParentViewConfiguration), $"BelongsTo<{nameof(EditProbe)}", "no detail route");

        // No configuration declares the parent at all.
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(BelongsToUnroutedParentViewConfiguration)),
            nameof(BelongsToUnroutedParentViewConfiguration), $"BelongsTo<{nameof(EditProbe)}", "no aggregate view configuration");
    }

    [Fact]
    public void Guard_BelongsTo_WithListUnder_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ViewProbeViewConfiguration), typeof(BelongsToWithListUnderViewConfiguration)),
            nameof(BelongsToWithListUnderViewConfiguration), $"BelongsTo<{nameof(ViewProbe)}", $"ListUnder<{nameof(ViewProbe)}>");

    [Fact]
    public void Guard_BelongsTo_ResponseIsNotTheGetOneResponse_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ParentProbeViewConfiguration), typeof(BelongsToWrongResponseViewConfiguration)),
            nameof(BelongsToWrongResponseViewConfiguration), nameof(ParentProbeResponse), nameof(ChildProbeResponse));

    [Fact]
    public void Guard_DetailUnderParent_Refusals()
    {
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(DetailUnderParentWithoutBelongsToViewConfiguration)),
            nameof(DetailUnderParentWithoutBelongsToViewConfiguration), "DetailUnderParent", "BelongsTo<TParent");
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ParentProbeViewConfiguration), typeof(DetailUnderParentAndDetailViewConfiguration)),
            nameof(DetailUnderParentAndDetailViewConfiguration), "Routes(detail:", "DetailUnderParent");
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ParentProbeViewConfiguration), typeof(DetailUnderParentDropsParentViewConfiguration)),
            nameof(DetailUnderParentDropsParentViewConfiguration), "/tst/children/", "carry both");
    }

    [Fact]
    public void Guard_FormParent_UnknownOrNonGuidProperty_Refuses()
    {
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ParentOnStringViewConfiguration)),
            nameof(ParentOnStringViewConfiguration), $"Parent(x => x.{nameof(CreateChildProbeCommand.Name)})", "wraps no Guid");

        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(ParentOnUnknownViewConfiguration)),
            nameof(ParentOnUnknownViewConfiguration), $"Parent(x => x.{nameof(CreateExtraParentProbeCommand.Extra)})", "no parameter");
    }

    [Fact]
    public void Guard_MoveWithoutTreeQuery_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(MoveWithoutTreeQueryViewConfiguration)),
            nameof(MoveWithoutTreeQueryViewConfiguration), nameof(MoveTreelessProbeCommand), $"ITreeQuery<{nameof(TreelessProbe)}>");

    [Fact]
    public void Guard_MoveTreeItemWithoutParentId_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(MoveTreeItemWithoutParentIdViewConfiguration)),
            nameof(MoveTreeItemWithoutParentIdViewConfiguration), nameof(MoveFlatTreeProbeCommand), nameof(FlatTreeItem), "ParentId");

    [Fact]
    public void Guard_MoveWithoutLabel_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(MoveWithoutLabelViewConfiguration)),
            nameof(MoveWithoutLabelViewConfiguration), nameof(MoveParentProbeCommand), "Move command with no default label");

    [Fact]
    public void Guard_MoveWithAnExtraValue_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(MoveWithExtraValueViewConfiguration)),
            nameof(MoveWithExtraValueViewConfiguration), nameof(MoveShapedMoveProbeCommand), "not (Id, NewParentId)");

    [Fact]
    public void Guard_MoveWithoutParentFieldText_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(MoveWithoutParentFieldTextViewConfiguration)),
            nameof(MoveWithoutParentFieldTextViewConfiguration), nameof(MoveUnlabelledMoveProbeCommand), "NewParentId", "no FieldText");

    [Fact]
    public void Guard_TreeOfAnotherItem_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(TreeOfAnotherItemViewConfiguration)),
            nameof(TreeOfAnotherItemViewConfiguration), $"Tree<{nameof(FlatTreeItem)}>()", "not the item");

    [Fact]
    public void Guard_SectionWithoutContext_Refuses() =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(typeof(SectionWithoutContextViewConfiguration)),
            nameof(SectionWithoutContextViewConfiguration), nameof(ContextlessTagsSection), "AggregateViewContext Context");

    [Theory]
    [InlineData(typeof(SectionWithRoutesViewConfiguration), "Routes(...)")]
    [InlineData(typeof(SectionWithListViewConfiguration), "List(...)")]
    [InlineData(typeof(SectionWithDetailViewConfiguration), "Detail(...)")]
    [InlineData(typeof(SectionWithFormViewConfiguration), "Form<AddParentProbeTagCommand>(...)")]
    [InlineData(typeof(SectionWithCommandViewConfiguration), "Command<AddParentProbeTagCommand>()")]
    public void Guard_ChildSectionWithRoutesOrList_Refuses(Type configuration, string declaration) =>
        AssertRefused(
            () => AggregateViewTestRegistry.Build(configuration),
            configuration.Name, $"Child<{nameof(ParentProbeTag)}>()", $"Section<{nameof(ParentProbeTagsSection)}>()", declaration);

    private static InvalidOperationException AssertRefused(Action build, params string[] named)
    {
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(build);

        Assert.All(named, name => Assert.Contains(name, refused.Message, StringComparison.Ordinal));
        return refused;
    }
}
