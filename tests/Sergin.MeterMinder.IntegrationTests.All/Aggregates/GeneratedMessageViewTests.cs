using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application.Configurations.Notifications;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Send;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Presentation.Blazor;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Validation;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates;

/// <summary>
/// The generated Messages pages: the list, the send form (its audience picker and body components, the pipeline's own
/// title rule) and the detail with its counts and Retract; and the drawer entry, shown only to a holder of Read. Every
/// message goes to a scope of the test's own tree.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class GeneratedMessageViewTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task MessagesList_Renders()
    {
        string html = await GetAsync("/nt/messages");

        Assert.Contains(">Messages<", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/nt/messages/new\"", html, StringComparison.Ordinal);
        Assert.Contains("Search title or message…", html, StringComparison.Ordinal);

        AggregateViewModel model = Model();
        Assert.Equal(
            ["AcknowledgedCount", "ExpiresAtUtc", "Importance", "ReadCount", "ScopeDeleted", "ScopeName", "SentAtUtc", "SentBy", "Title"],
            model.ListFields.Where(field => !field.Hidden).Select(field => field.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SendForm_ValidatesTitle()
    {
        AggregateViewModel model = Model();
        Assert.NotNull(model.Create);

        FormFieldView audience = Assert.Single(model.CreateFields, field => field.Name == nameof(SendMessageCommand.AudienceScopeId));
        Assert.Equal(typeof(MessageAudienceInput), audience.Component);
        Assert.Equal(typeof(MessageBodyInput), Assert.Single(model.CreateFields, field => field.Name == nameof(SendMessageCommand.Body)).Component);
        Assert.Equal(typeof(MessageExpiryInput), Assert.Single(model.CreateFields, field => field.Name == nameof(SendMessageCommand.ExpiresAtUtc)).Component);

        using IServiceScope scope = factory.Services.CreateScope();
        ISerginFormValidator validator = scope.ServiceProvider.GetRequiredService<ISerginFormValidator>();
        Dictionary<string, object?> values = new(StringComparer.Ordinal)
        {
            [nameof(SendMessageCommand.Title)] = new string('t', MessageTitle.MaxLength + 1),
            [nameof(SendMessageCommand.Body)] = "body",
        };

        IReadOnlyCollection<string> messages = await model.Create!.Invoker.ValidateAsync(
            validator, model.Create.Build(Guid.Empty, values), nameof(SendMessageCommand.Title));

        Assert.Contains(messages, message => message.Contains("'Title'", StringComparison.Ordinal));

        string html = await GetAsync("/nt/messages/new");
        Assert.Contains(">New message<", html, StringComparison.Ordinal);
        Assert.Contains("Audience", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_ShowsCounts()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        SendMessageCommandResponse sent = await tree.SendAsync(new SendMessageCommand(
            tree.North, new MessageTitle("Detail probe"), new MessageBody("Probe body."), NotificationImportance.Important, null));

        string html = await GetAsync($"/nt/messages/{sent.Id}");

        Assert.Contains("Detail probe", html, StringComparison.Ordinal);
        Assert.Contains("Probe body.", html, StringComparison.Ordinal);
        Assert.Contains("North Region", html, StringComparison.Ordinal);
        Assert.Contains(">Read<", html, StringComparison.Ordinal);
        Assert.Contains(">Acknowledged<", html, StringComparison.Ordinal);
        Assert.Contains(">Important<", html, StringComparison.Ordinal);
        Assert.Contains(">Retract<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nav_MessagesEntry_GatedOnRead()
    {
        Assert.Equal(MessagePermissions.Read, NotificationsNavigation.Messages.RequiredPermission);

        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, MessagePermissions.Read.Permission);
        TestCaller other = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Assert.Contains("href=\"/nt/messages\"", await GetAsAsync(reader, "/"), StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/nt/messages\"", await GetAsAsync(other, "/"), StringComparison.Ordinal);
        Assert.Contains("href=\"/nt/messages\"", await GetAsync("/"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nav_MessagesEntry_FollowsTheInbox()
    {
        Assert.Equal(500, NotificationsNavigation.Inbox.Order);
        Assert.Equal(510, NotificationsNavigation.Messages.Order);

        string html = await GetAsync("/");
        int inbox = html.IndexOf("href=\"/nt/inbox\"", StringComparison.Ordinal);
        int messages = html.IndexOf("href=\"/nt/messages\"", StringComparison.Ordinal);

        Assert.True(inbox >= 0 && inbox < messages);
    }

    private AggregateViewModel Model() => factory.Services.GetRequiredService<AggregateViewRegistry>().For<Notification>();

    private async Task<string> GetAsync(string path)
    {
        using HttpClient client = factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private async Task<string> GetAsAsync(IUserContext caller, string path)
    {
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller))));
        using HttpClient client = host.CreateClient();

        return WebUtility.HtmlDecode(await client.GetStringAsync(new Uri(path, UriKind.Relative)));
    }

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }
}
