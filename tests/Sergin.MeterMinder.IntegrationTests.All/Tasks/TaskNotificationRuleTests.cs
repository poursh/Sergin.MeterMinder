using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Tasks;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>Which finished runs raise an alert: a run a person asked for always, a cron firing only when it did not fully work.</summary>
public sealed class TaskNotificationRuleTests
{
    [Theory]
    [InlineData(TaskRunTrigger.Manual, RunOutcome.Succeeded, "sys.task.succeeded")]
    [InlineData(TaskRunTrigger.Manual, RunOutcome.Cancelled, "sys.task.cancelled")]
    [InlineData(TaskRunTrigger.Once, RunOutcome.PartlyFailed, "sys.task.partly-failed")]
    [InlineData(TaskRunTrigger.ScheduleNow, RunOutcome.Failed, "sys.task.failed")]
    [InlineData(TaskRunTrigger.Schedule, RunOutcome.Succeeded, null)]
    [InlineData(TaskRunTrigger.Schedule, RunOutcome.Cancelled, null)]
    [InlineData(TaskRunTrigger.Schedule, RunOutcome.PartlyFailed, "sys.task.partly-failed")]
    [InlineData(TaskRunTrigger.Schedule, RunOutcome.Failed, "sys.task.failed")]
    [InlineData(TaskRunTrigger.Manual, RunOutcome.Skipped, null)]
    public void KindFor_FollowsTheTable(TaskRunTrigger trigger, RunOutcome outcome, string? expected) =>
        Assert.Equal(expected, TaskNotifications.KindFor(trigger, outcome)?.Name);

    [Fact]
    public void AllTaskKinds_AreNormal() =>
        Assert.All(TaskNotifications.Kinds, kind => Assert.Equal(NotificationImportance.Normal, kind.Importance));

    [Fact]
    public void AllTaskKinds_AreInTheSysSchema() =>
        Assert.All(TaskNotifications.Kinds, kind => Assert.Equal("sys", kind.Schema));
}
