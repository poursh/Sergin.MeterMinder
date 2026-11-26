using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// The in-process notification signal, the notifier's shape: a user's subscribers hear that user's signal and every
/// broadcast, nobody else's, never after they unsubscribe, under the subscriber's culture, and a subscriber that throws
/// reaches neither the publisher nor the other subscribers.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationSignalTests(SerginWebApiFactory<Program> factory)
{
    private INotificationSignal Signal => factory.Services.GetRequiredService<INotificationSignal>();

    [Fact]
    public void Subscriber_HearsItsUsersSignal_NotAnotherUsers()
    {
        var user = new UserId(Guid.CreateVersion7());
        int heard = 0;

        using IDisposable subscription = Signal.Subscribe(user, () =>
        {
            Interlocked.Increment(ref heard);
            return Task.CompletedTask;
        });

        Signal.Publish(new UserId(Guid.CreateVersion7()));
        Assert.Equal(0, heard);

        Signal.Publish(user);
        Assert.Equal(1, heard);
    }

    [Fact]
    public void Broadcast_ReachesEverySubscriber()
    {
        int heard = 0;

        using IDisposable first = Signal.Subscribe(new UserId(Guid.CreateVersion7()), Count);
        using IDisposable second = Signal.Subscribe(new UserId(Guid.CreateVersion7()), Count);

        Signal.PublishBroadcast();

        // Other tests' open subscribers may hear it too; at least these two did.
        Assert.True(Volatile.Read(ref heard) >= 2);

        Task Count()
        {
            Interlocked.Increment(ref heard);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void Disposed_Subscription_HearsNothing()
    {
        var user = new UserId(Guid.CreateVersion7());
        int heard = 0;

        IDisposable subscription = Signal.Subscribe(user, () =>
        {
            Interlocked.Increment(ref heard);
            return Task.CompletedTask;
        });
        subscription.Dispose();

        Signal.Publish(user);
        Signal.PublishBroadcast();

        Assert.Equal(0, heard);
    }

    [Fact]
    public void AFailingSubscriber_BreaksNeitherThePublisherNorTheOthers()
    {
        var user = new UserId(Guid.CreateVersion7());
        int heard = 0;

        using IDisposable failing = Signal.Subscribe(user, () => throw new InvalidOperationException("subscriber failed"));
        using IDisposable healthy = Signal.Subscribe(user, () =>
        {
            Interlocked.Increment(ref heard);
            return Task.CompletedTask;
        });

        Signal.Publish(user);

        Assert.Equal(1, heard);
    }

    /// <summary>
    /// A handler runs under the subscriber's culture, not the publisher's: a Blazor circuit subscribes in the viewer's
    /// language, while the consumer publishes from a relay thread in the host's default one. Without this the bell
    /// would re-render in the default language on every signal.
    /// </summary>
    [Fact]
    public async Task Signal_CapturesSubscriberCulture()
    {
        var user = new UserId(Guid.CreateVersion7());
        CultureInfo heardCulture = CultureInfo.InvariantCulture;
        CultureInfo heardUiCulture = CultureInfo.InvariantCulture;
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        IDisposable subscription;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fa");
            subscription = Signal.Subscribe(user, () =>
            {
                heardCulture = CultureInfo.CurrentCulture;
                heardUiCulture = CultureInfo.CurrentUICulture;
                return Task.CompletedTask;
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }

        using (subscription)
        {
            await Task.Run(() =>
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
                Signal.Publish(user);
            });
        }

        Assert.Equal("fa", heardCulture.Name);
        Assert.Equal("fa", heardUiCulture.Name);
    }
}
