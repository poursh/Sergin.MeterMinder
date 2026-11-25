using System.Diagnostics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Events;

/// <summary>
/// With no trace and no ambient correlation, the rows one domain event's translators write share one correlation
/// id, while two separate domain events get their own.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class OutboxCorrelationTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private WebApplicationFactory<Program> eventsFactory = default!;

    public async Task InitializeAsync()
    {
        eventsFactory = OutboxTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            OutboxTestHost.RemoveRelayService(services);
            services.AddTransient<IIntegrationEventTranslator<TestAggregateCreated>, SecondTestAggregateCreatedTranslator>();
        }));
        await OutboxTestHost.ResetSchemaAsync(eventsFactory);
    }

    public async Task DisposeAsync()
    {
        await eventsFactory.DisposeAsync();
    }

    [Fact]
    public async Task TwoRowsFromOneDomainEvent_WithNoTrace_ShareACorrelationId()
    {
        Activity.Current = null;

        using (IServiceScope scope = eventsFactory.Services.CreateScope())
        {
            TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();
            context.Aggregates.Add(TestAggregate.Create("one"));
            context.Aggregates.Add(TestAggregate.Create("two"));
            await context.SaveChangesAsync();
        }

        using IServiceScope readScope = eventsFactory.Services.CreateScope();
        TestEventsDbContext readContext = readScope.ServiceProvider.GetRequiredService<TestEventsDbContext>();
        List<OutboxMessage> rows = await readContext.OutboxMessages.AsNoTracking().ToListAsync();

        Assert.Equal(4, rows.Count);
        IReadOnlyList<IGrouping<string, OutboxMessage>> groups = [.. rows.GroupBy(row => row.CorrelationId)];
        Assert.Equal(2, groups.Count);
        Assert.All(groups, group => Assert.Equal(2, group.Count()));
    }

    private sealed class SecondTestAggregateCreatedTranslator : IIntegrationEventTranslator<TestAggregateCreated>
    {
        public IIntegrationEvent Translate(TestAggregateCreated domainEvent)
            => new TestAggregateCreatedIntegrationEvent(Guid.CreateVersion7(), domainEvent.OccurredOnUtc, domainEvent.AggregateId, domainEvent.Name);
    }
}
