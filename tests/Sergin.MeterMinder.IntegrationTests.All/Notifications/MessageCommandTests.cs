using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application.Configurations.Notifications;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetList;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetOne;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetSummary;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Retract;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Send;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.Administration.UserAccess.Application.Contracts.Scopes.Commands.Delete;
using Sergin.Administration.UserAccess.Domain.Scopes;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// Administrator messages (spec section 3): Send checked on the audience scope, Retract as a soft delete, and the admin
/// list and detail filtered by the caller's Read grants at or above the audience. Every message goes to a scope inside
/// the test's own <see cref="RbacScenario"/> tree, never the real Root (the binding rule in <see cref="NotificationReachTests"/>).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class MessageCommandTests(SerginWebApiFactory<Program> factory)
{
    private static readonly SharedKernel.Domain.Securities.Permission Send = MessagePermissions.Send.Permission;
    private static readonly SharedKernel.Domain.Securities.Permission Read = MessagePermissions.Read.Permission;

    [Fact]
    public async Task Send_RegionalManager_ToOwnRegion_Succeeds()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, Send, Read);
        TestCaller operatorBelow = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);
        TestCaller south = await tree.CreateGrantedCallerAsync(tree.South, RbacScenario.Read);

        ErrorOr<SendMessageCommandResponse> sent = await SendAsync(tree, tree.North, caller: manager);

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.Contains(sent.Value.Id, await InboxIdsAsync(tree, operatorBelow));
        Assert.Contains(sent.Value.Id, await InboxIdsAsync(tree, manager));
        Assert.DoesNotContain(sent.Value.Id, await InboxIdsAsync(tree, south));
    }

    [Fact]
    public async Task Send_RegionalManager_ToParent_Forbidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, Send, Read);

        ErrorOr<SendMessageCommandResponse> sent = await SendAsync(tree, tree.Company, caller: manager);

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.Forbidden, sent.FirstError.Type);
    }

    [Fact]
    public async Task Send_TitleTooLong_ValidationError()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);

        ErrorOr<SendMessageCommandResponse> sent = await SendAsync(tree, tree.North, title: new string('t', MessageTitle.MaxLength + 1));

        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(SendMessageCommand.Title), error.Code);
    }

    [Fact]
    public async Task Send_ExpiryInThePast_ValidationError()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);

        ErrorOr<SendMessageCommandResponse> sent = await SendAsync(tree, tree.North, expiresAtUtc: DateTime.UtcNow.AddMinutes(-5));

        Assert.True(sent.IsError);
        Assert.Equal(nameof(SendMessageCommand.ExpiresAtUtc), Assert.Single(sent.Errors).Code);
    }

    [Fact]
    public async Task Send_Important_ShowsBannerToFeederOperator()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, Send, Read);
        TestCaller feeder = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);

        Guid id = (await SendAsync(tree, tree.North, caller: manager, importance: NotificationImportance.Important)).Value.Id;

        NotificationSummary summary = await tree.SendAsync(new GetMyNotificationSummaryQuery(), feeder);
        Assert.Equal(id, summary.Banner?.Id);
        Assert.Equal("Maintenance tonight", summary.Banner?.Title);
    }

    [Fact]
    public async Task Retract_HidesFromInboxes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller feeder = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);
        Guid id = (await SendAsync(tree, tree.North, importance: NotificationImportance.Important)).Value.Id;
        Assert.Contains(id, await InboxIdsAsync(tree, feeder));

        RetractMessageCommandResponse retracted = await tree.SendAsync(new RetractMessageCommand(new NotificationId(id)));

        Assert.Equal(id, retracted.Id);
        Assert.DoesNotContain(id, await InboxIdsAsync(tree, feeder));
        Assert.Null((await tree.SendAsync(new GetMyNotificationSummaryQuery(), feeder)).Banner);
        Assert.DoesNotContain(id, (await ListAsync(tree, null)).Select(item => item.Id));
    }

    [Fact]
    public async Task Retract_Twice_NotFound()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Guid id = (await SendAsync(tree, tree.North)).Value.Id;
        await tree.SendAsync(new RetractMessageCommand(new NotificationId(id)));

        ErrorOr<RetractMessageCommandResponse> again = await tree.TrySendAsync(new RetractMessageCommand(new NotificationId(id)));

        Assert.Equal(ErrorType.NotFound, again.FirstError.Type);
    }

    [Fact]
    public async Task Retract_RegionalManager_ParentMessage_NotFound()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, Send, Read);
        Guid id = (await SendAsync(tree, tree.Company)).Value.Id;

        ErrorOr<RetractMessageCommandResponse> retracted = await tree.TrySendAsync(new RetractMessageCommand(new NotificationId(id)), manager);

        Assert.Equal(ErrorType.NotFound, retracted.FirstError.Type);
    }

    [Fact]
    public async Task Retract_DeletedScope_ByAdminAbove_Succeeds()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller admin = await tree.CreateGrantedCallerAsync(tree.Company, Send, Read);
        Guid id = (await SendAsync(tree, tree.Feeder2)).Value.Id;

        ErrorOr<Deleted> deleted = await tree.TrySendAsync(new DeleteScopeCommand(new ScopeId(tree.Feeder2), Cascade: true));
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        ErrorOr<RetractMessageCommandResponse> retracted = await tree.TrySendAsync(new RetractMessageCommand(new NotificationId(id)), admin);

        Assert.False(retracted.IsError, retracted.IsError ? retracted.FirstError.Description : string.Empty);
        Assert.DoesNotContain(id, (await ListAsync(tree, admin)).Select(item => item.Id));
    }

    [Fact]
    public async Task Retract_InReadReachWithoutSend_Forbidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, Read);
        TestCaller sender = await tree.CreateGrantedCallerAsync(tree.South, Send);
        Guid id = (await SendAsync(tree, tree.North)).Value.Id;

        ErrorOr<RetractMessageCommandResponse> retracted = await tree.TrySendAsync(new RetractMessageCommand(new NotificationId(id)), reader);
        ErrorOr<RetractMessageCommandResponse> elsewhere = await tree.TrySendAsync(new RetractMessageCommand(new NotificationId(id)), sender);

        Assert.Equal(ErrorType.Forbidden, retracted.FirstError.Type);
        Assert.Equal(ErrorType.NotFound, elsewhere.FirstError.Type);
    }

    /// <summary>
    /// The send form's expiry day ends at midnight in the viewer's zone: today, picked in Tehran (UTC+3:30), is accepted
    /// and stored as the UTC instant Tehran's today ends, not as UTC midnight of that date.
    /// </summary>
    [Fact]
    public async Task Send_ExpiryToday_InNonUtcZone_EndsThatDay()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        var tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        DateTime today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tehran).Date;
        DateTime expected = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(today.AddDays(1), DateTimeKind.Unspecified), tehran);

        DateTime expiry = MessageExpiryDay.EndOfDayUtc(today, tehran);

        Assert.Equal(expected, expiry);
        Assert.Equal(DateTimeKind.Utc, expiry.Kind);
        Assert.Equal(today, MessageExpiryDay.DayOf(expiry, tehran));

        ErrorOr<SendMessageCommandResponse> sent = await SendAsync(tree, tree.North, expiresAtUtc: expiry);
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);

        MessageQueryResponse stored = await tree.SendAsync(new GetMessageByIdQueryCommand(new NotificationId(sent.Value.Id)));
        Assert.Equal(expected, stored.ExpiresAtUtc);
    }

    [Fact]
    public async Task AdminList_NorthAdmin_SeesNorthOnly()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller northAdmin = await tree.CreateGrantedCallerAsync(tree.North, Read);
        Guid company = (await SendAsync(tree, tree.Company)).Value.Id;
        Guid north = (await SendAsync(tree, tree.North)).Value.Id;
        Guid feeder = (await SendAsync(tree, tree.Feeder1)).Value.Id;
        Guid south = (await SendAsync(tree, tree.South)).Value.Id;

        IReadOnlyCollection<GetMessageListItem> listed = await ListAsync(tree, northAdmin);

        Assert.Equal([feeder, north], listed.Select(item => item.Id));
        Assert.DoesNotContain(company, listed.Select(item => item.Id));
        Assert.DoesNotContain(south, listed.Select(item => item.Id));
        GetMessageListItem item = listed.Single(candidate => candidate.Id == north);
        Assert.Equal("North Region", item.ScopeName);
        Assert.False(item.ScopeDeleted);
        Assert.Equal(tree.North, item.AudienceScopeId);
        Assert.Equal("Maintenance tonight", item.Title);
        Assert.NotEmpty(item.SentBy);
    }

    [Fact]
    public async Task AdminList_RootAdmin_SeesAllWithDeletedMarked()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller rootAdmin = await tree.CreateGrantedCallerAsync(tree.Company, Read);
        Guid north = (await SendAsync(tree, tree.North)).Value.Id;
        Guid south = (await SendAsync(tree, tree.South)).Value.Id;
        Guid feeder = (await SendAsync(tree, tree.Feeder2)).Value.Id;

        ErrorOr<Deleted> deleted = await tree.TrySendAsync(new DeleteScopeCommand(new ScopeId(tree.Feeder2), Cascade: true));
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        IReadOnlyCollection<GetMessageListItem> listed = await ListAsync(tree, rootAdmin);

        Assert.Equal([feeder, south, north], listed.Select(item => item.Id));
        GetMessageListItem gone = listed.Single(item => item.Id == feeder);
        Assert.True(gone.ScopeDeleted);
        Assert.Empty(gone.ScopeName);
        Assert.All(listed.Where(item => item.Id != feeder), item => Assert.False(item.ScopeDeleted));

        MessageQueryResponse detail = await tree.SendAsync(new GetMessageByIdQueryCommand(new NotificationId(feeder)), rootAdmin);
        Assert.True(detail.ScopeDeleted);
    }

    [Fact]
    public async Task AdminList_WithoutRead_Forbidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        ErrorOr<ListQueryResponse<GetMessageListItem>> listed =
            await tree.TrySendAsync(new GetMessageListQueryCommand(Paggination.Create(10, 1)), reader);

        Assert.Equal(ErrorType.Forbidden, listed.FirstError.Type);
    }

    [Fact]
    public async Task GetOne_OutOfReach_NotFound()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller southAdmin = await tree.CreateGrantedCallerAsync(tree.South, Read);
        TestCaller northAdmin = await tree.CreateGrantedCallerAsync(tree.North, Read);
        Guid id = (await SendAsync(tree, tree.North)).Value.Id;

        ErrorOr<MessageQueryResponse> outOfReach = await tree.TrySendAsync(new GetMessageByIdQueryCommand(new NotificationId(id)), southAdmin);
        MessageQueryResponse inReach = await tree.SendAsync(new GetMessageByIdQueryCommand(new NotificationId(id)), northAdmin);

        Assert.Equal(ErrorType.NotFound, outOfReach.FirstError.Type);
        Assert.Equal("The substation is offline from 22:00.", inReach.Body);
    }

    [Fact]
    public async Task GetOne_CountsReadsAndAcknowledgements()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller first = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);
        TestCaller second = await tree.CreateGrantedCallerAsync(tree.Feeder2, RbacScenario.Read);
        Guid id = (await SendAsync(tree, tree.North, importance: NotificationImportance.Important)).Value.Id;

        await tree.SendAsync(new Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Acknowledge.AcknowledgeNotificationCommand(new NotificationId(id)), first);
        await tree.SendAsync(new Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.MarkRead.MarkNotificationsReadCommand([new NotificationId(id)]), second);

        MessageQueryResponse message = await tree.SendAsync(new GetMessageByIdQueryCommand(new NotificationId(id)));

        Assert.Equal(2, message.ReadCount);
        Assert.Equal(1, message.AcknowledgedCount);
    }

    [Fact]
    public async Task Send_ExpiresAt_HiddenAfterExpiry()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller feeder = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);
        Guid id = (await SendAsync(tree, tree.North, expiresAtUtc: DateTime.UtcNow.AddHours(1))).Value.Id;
        Assert.Contains(id, await InboxIdsAsync(tree, feeder));

        // The inbox compares with the database clock (now()), so the expiry is moved past it rather than waited for.
        await ExpireAsync(id);

        Assert.DoesNotContain(id, await InboxIdsAsync(tree, feeder));
        Assert.Contains(id, (await ListAsync(tree, null)).Select(item => item.Id));
    }

    private static Task<ErrorOr<SendMessageCommandResponse>> SendAsync(
        RbacScenario tree,
        Guid audience,
        TestCaller? caller = null,
        string title = "Maintenance tonight",
        NotificationImportance importance = NotificationImportance.Normal,
        DateTime? expiresAtUtc = null) =>
        tree.TrySendAsync(
            new SendMessageCommand(audience, new MessageTitle(title), new MessageBody("The substation is offline from 22:00."), importance, expiresAtUtc),
            caller);

    // Every tree-local message the caller reaches; messages of other tests' trees lie outside a tree-local grant, and the
    // development user's list is filtered to this tree's ids by the callers.
    private static async Task<IReadOnlyCollection<GetMessageListItem>> ListAsync(RbacScenario tree, TestCaller? caller)
    {
        ListQueryResponse<GetMessageListItem> listed = await tree.SendAsync(new GetMessageListQueryCommand(Paggination.Create(100, 1)), caller);
        HashSet<Guid> scopes = [tree.Company, tree.North, tree.South, tree.Feeder1, tree.Feeder2];

        return [.. listed.Data.Where(item => scopes.Contains(item.AudienceScopeId))];
    }

    private static async Task<IReadOnlyCollection<Guid>> InboxIdsAsync(RbacScenario tree, TestCaller caller) =>
        [.. (await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(200, 1)), caller)).Data.Select(item => item.Id)];

    private async Task ExpireAsync(Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE nt.notification SET expires_at_utc = now() - interval '1 minute' WHERE id = @Id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "Id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync();
    }
}
