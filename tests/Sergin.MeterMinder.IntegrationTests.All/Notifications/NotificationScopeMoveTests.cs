using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetList;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetSummary;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Send;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.UserAccess.Application.Contracts.Scopes.Commands.Move;
using Sergin.Administration.UserAccess.Domain.Scopes;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// After a scope move the audience path follows the scope (spec section 5, reach after moves): a message sent to a
/// feeder that moves from North to South is reached by a South holder and no longer by a North-only one, its banner
/// follows, and the admin list does not mark it as a deleted scope. The move event runs through UserAccess's outbox by
/// hand, in the tree of this test only (the binding rule in <see cref="NotificationReachTests"/>).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationScopeMoveTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task ScopeMove_RewritesAudiencePath()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller southManager = await tree.CreateGrantedCallerAsync(tree.South, RbacScenario.Read);
        TestCaller northManager = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        TestCaller feederOperator = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);
        TestCaller listReader = await tree.CreateGrantedCallerAsync(tree.Company, RbacScenario.Read, MessageRead);

        ErrorOr<SendMessageCommandResponse> sent = await tree.TrySendAsync(
            new SendMessageCommand(tree.Feeder1, new MessageTitle("Feeder 1 outage"), new MessageBody("Back at noon."), NotificationImportance.Important, null));
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Guid id = sent.Value.Id;

        Assert.Contains(id, await InboxIdsAsync(tree, northManager));
        Assert.DoesNotContain(id, await InboxIdsAsync(tree, southManager));
        Assert.Null((await tree.SendAsync(new GetMyNotificationSummaryQuery(), northManager)).Banner);
        Assert.Equal(id, (await tree.SendAsync(new GetMyNotificationSummaryQuery(), feederOperator)).Banner?.Id);

        Assert.False((await tree.TrySendAsync(new MoveScopeCommand(new ScopeId(tree.Feeder1), new ScopeId(tree.South)))).IsError);
        string moved = await PathOfAsync(tree.Feeder1);
        Assert.StartsWith(await PathOfAsync(tree.South), moved, StringComparison.Ordinal);

        await RelayUntilAsync(async () => await StoredPathAsync(id) == moved);

        Assert.Contains(id, await InboxIdsAsync(tree, southManager));
        Assert.DoesNotContain(id, await InboxIdsAsync(tree, northManager));
        Assert.Equal(1, (await tree.SendAsync(new GetMyNotificationSummaryQuery(), southManager)).UnreadCount);
        Assert.Equal(0, (await tree.SendAsync(new GetMyNotificationSummaryQuery(), northManager)).UnreadCount);
        Assert.Equal(id, (await tree.SendAsync(new GetMyNotificationSummaryQuery(), feederOperator)).Banner?.Id);

        ListQueryResponse<GetMessageListItem> listed = await tree.SendAsync(new GetMessageListQueryCommand(Paggination.Create(100, 1)), listReader);
        GetMessageListItem item = Assert.Single(listed.Data, candidate => candidate.Id == id);
        Assert.False(item.ScopeDeleted);
        Assert.Equal(tree.Feeder1, item.AudienceScopeId);
    }

    private static readonly SharedKernel.Domain.Securities.Permission MessageRead =
        Sergin.Administration.Notifications.Application.Configurations.Notifications.MessagePermissions.Read.Permission;

    private static async Task<IReadOnlyCollection<Guid>> InboxIdsAsync(RbacScenario tree, TestCaller caller) =>
        [.. (await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(200, 1)), caller)).Data.Select(item => item.Id)];

    private async Task<string> PathOfAsync(Guid scopeId)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        return (await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(scopeId))!;
    }

    private async Task<string?> StoredPathAsync(Guid id)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await using System.Data.Common.DbConnection connection =
            await scope.ServiceProvider.GetRequiredService<Sergin.SharedKernel.Infrastracture.Data.IDbConnectionFactory>().CreateConnectionAsync();

        return await Dapper.SqlMapper.ExecuteScalarAsync<string?>(connection, "SELECT audience_scope_path::text FROM nt.notification WHERE id = @Id;", new { Id = id });
    }

    /// <summary>Runs UserAccess's outbox until <paramref name="done"/> holds; the background relay may get there first.</summary>
    private async Task RelayUntilAsync(Func<Task<bool>> done)
    {
        IOutboxRelaySource userAccess = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "ua");

        for (int attempt = 0; attempt < 40; attempt++)
        {
            if (await done())
            {
                return;
            }

            await userAccess.RelayOnceAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        Assert.Fail("The scope move never reached the notification's audience path.");
    }
}
