using System.Data.Common;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Tasks;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Errors;

namespace Sergin.MeterMinder.IntegrationTests.All.Concurrency;

/// <summary>
/// A save that hits a unique index: SerginDbContext turns Postgres' 23505 into <see cref="UniqueKeyConflictException"/>
/// naming the index, and a command whose save throws it answers <see cref="UniqueKeyErrors.Taken"/>, a Conflict rendered
/// as "Saved meanwhile". Against the test-only <see cref="TestUniqueDbContext"/>.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class UniqueKeyConflictTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string ResetSchemaSql = "DROP SCHEMA IF EXISTS test_unique CASCADE; CREATE SCHEMA test_unique;";

    private WebApplicationFactory<Program> uniqueFactory = default!;

    public async Task InitializeAsync()
    {
        uniqueFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices((context, services) =>
        {
            services.AddModuleDbContext<TestUniqueDbContext, ITestUniqueDbContext, ITestUniqueUnitOfWork>(
                context.Configuration.GetSection("Sergin"), TestUniqueDbContext.Schema);
            services.AddTransient<IRequestHandler<PackCrateCommand, ErrorOr<Success>>, PackCrateCommandHandler>();
        }));

        using IServiceScope scope = uniqueFactory.Services.CreateScope();
        TestUniqueDbContext context = scope.ServiceProvider.GetRequiredService<TestUniqueDbContext>();

        await context.Database.ExecuteSqlRawAsync(ResetSchemaSql);
        await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
    }

    public async Task DisposeAsync() => await uniqueFactory.DisposeAsync();

    [Fact]
    public async Task SaveChanges_DuplicateKey_ThrowsUniqueKeyConflictWithIndexName()
    {
        string code = UniqueCode();
        await SaveNewAsync(code);

        using (IServiceScope scope = uniqueFactory.Services.CreateScope())
        {
            TestUniqueDbContext context = scope.ServiceProvider.GetRequiredService<TestUniqueDbContext>();
            context.Crates.Add(Crate.Create(code));

            UniqueKeyConflictException thrown = await Assert.ThrowsAsync<UniqueKeyConflictException>(() => context.SaveChangesAsync());
            Assert.Equal(TestUniqueDbContext.CodeIndexName, thrown.ConstraintName);
            Assert.IsType<DbUpdateException>(thrown.InnerException);
        }

        using (IServiceScope scope = uniqueFactory.Services.CreateScope())
        {
            TestUniqueDbContext context = scope.ServiceProvider.GetRequiredService<TestUniqueDbContext>();
            context.Crates.Add(Crate.Create(code));

            UniqueKeyConflictException thrown = Assert.Throws<UniqueKeyConflictException>(() => context.SaveChanges());
            Assert.Equal(TestUniqueDbContext.CodeIndexName, thrown.ConstraintName);
        }
    }

    [Fact]
    public async Task Command_DuplicateKeyOnSave_ReturnsUniqueKeyTaken()
    {
        string code = UniqueCode();
        Assert.False((await SendAsync(new PackCrateCommand(code))).IsError);

        ErrorOr<Success> again = await SendAsync(new PackCrateCommand(code));

        Assert.True(again.IsError);
        Assert.Equal("General.UniqueKeyTaken", again.FirstError.Code);
        Assert.Equal(ErrorType.Conflict, again.FirstError.Type);
        Assert.True(UniqueKeyErrors.IsTaken(again.FirstError));
    }

    [Fact]
    public void Problem_UniqueKeyTaken_RendersSavedMeanwhile()
    {
        SerginProblem problem = SerginProblemFactory.Create(
            UniqueKeyErrors.Taken, uniqueFactory.Services.GetRequiredService<IStringLocalizer>());

        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal("Saved meanwhile", problem.Title);
        Assert.Equal("Someone saved the same value meanwhile. Reload and try again.", problem.Detail);
        Assert.Equal(ErrorTexts.UniqueKeyTaken.Title.Default, problem.Title);
    }

    private static string UniqueCode() => $"crate-{Guid.CreateVersion7()}";

    private async Task SaveNewAsync(string code)
    {
        using IServiceScope scope = uniqueFactory.Services.CreateScope();
        TestUniqueDbContext context = scope.ServiceProvider.GetRequiredService<TestUniqueDbContext>();
        context.Crates.Add(Crate.Create(code));
        await context.SaveChangesAsync();
    }

    private async Task<ErrorOr<Success>> SendAsync(PackCrateCommand command)
    {
        using IServiceScope scope = uniqueFactory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(command);
    }
}

/// <summary>Packs a crate with the given code: the second send of one code hits the unique index on save.</summary>
internal sealed record PackCrateCommand(string Code) : ICommand<Success>;

internal sealed class PackCrateCommandHandler(TestUniqueDbContext context) : IRequestHandler<PackCrateCommand, ErrorOr<Success>>
{
    public async Task<ErrorOr<Success>> Handle(PackCrateCommand request, CancellationToken cancellationToken)
    {
        context.Crates.Add(Crate.Create(request.Code));
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success;
    }
}

/// <summary>
/// A duplicate key inside a task run item: the item runs through the pipeline, so it fails once with
/// <see cref="UniqueKeyErrors.Taken"/> rather than being retried as an exception until it is exhausted.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class UniqueKeyConflictTaskTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string TouchName = "tst.probes.touch";

    private WebApplicationFactory<Program> host = default!;
    private RbacScenario tree = default!;

    private FakeTaskEngine Engine => host.Services.GetRequiredService<FakeTaskEngine>();

    public async Task InitializeAsync()
    {
        host = TaskTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<FakeTaskEngine>();
            services.Replace(ServiceDescriptor.Singleton<ITaskEngine>(provider => provider.GetRequiredService<FakeTaskEngine>()));
            services.AddTransient<IRequestHandler<TouchProbeCommand, ErrorOr<Success>>, DuplicateProbeCommandHandler>();
        }));

        await TaskTestHost.ResetSchemaAsync(host);
        tree = await RbacScenario.BuildAsync(host);
    }

    public async Task DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task TaskItem_DuplicateKey_FailsOnceWithUniqueKeyTaken()
    {
        TestCaller user = await tree.CreateGrantedCallerAsync(tree.North, ScheduleProbePermissions.Touch.Permission);
        ScheduleProbeId probe = await CreateProbeAsync(tree.Feeder1);

        Guid run = await StartRunAsync(user, tree.North, probe.Value);
        await Engine.DrainAsync(host.Services);

        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        TaskRunItem item = Assert.Single(await context.TaskRunItems.AsNoTracking().Where(one => one.RunId == run).ToListAsync());

        Assert.Equal(TaskRunItemStatus.Failed, item.Status);
        Assert.Equal("General.UniqueKeyTaken", item.ErrorCode);
        Assert.Equal(1, item.Attempts);
    }

    private async Task<ScheduleProbeId> CreateProbeAsync(Guid scopeId)
    {
        using IServiceScope scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();

        var probe = ScheduleProbe.Create();
        context.Probes.Add(probe);
        await context.SaveChangesAsync();

        return probe.Id;
    }

    private async Task<Guid> StartRunAsync(TestCaller user, Guid scopeId, Guid target)
    {
        using IServiceScope scope = host.Services.CreateScope();
        string path = (await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(scopeId))!;
        string arguments = TaskCommandFactory.ToArguments(new TouchProbeCommand(new(Guid.Empty), new ProbeNote("duplicate")));

        var run = TaskRun.Start(
            new TaskRunDefinition(null, TaskRunTrigger.Once, user.Id, scopeId, path, TouchName, arguments), 1, DateTime.UtcNow);
        var item = TaskRunItem.Create(run.Id, target, DateTime.UtcNow);

        ITaskStore store = scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(TasksDbContext.Schema);
        store.AddRun(run, [item]);
        await store.SaveAsync(CancellationToken.None);
        await Engine.EnqueueRunItemAsync(new TaskRunItemReference(TasksDbContext.Schema, item.Id), CancellationToken.None);

        return run.Id;
    }
}

/// <summary>Inserts a second probe under the target's id: the save hits the probes' primary key.</summary>
internal sealed class DuplicateProbeCommandHandler(TasksDbContext context) : ICommandHandler<TouchProbeCommand>
{
    public async Task<ErrorOr<Success>> Handle(TouchProbeCommand request, CancellationToken cancellationToken)
    {
        var duplicate = ScheduleProbe.Create();
        context.Entry(duplicate).Property(probe => probe.Id).CurrentValue = request.Id;
        context.Probes.Add(duplicate);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success;
    }
}

/// <summary>
/// Two people create the same unique value at once, through the real slices: both may pass the validator's lookup, and the
/// loser's save hits the unique index. Each round ends with exactly one success and the other refused, never an exception:
/// a Conflict (<c>General.UniqueKeyTaken</c>) when the save lost, or another Conflict or a Validation error when the handler
/// or validator already saw the winner (for example <c>FirmwareObjectList.ListExists</c>).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class UniqueKeyConflictRaceTests(SerginWebApiFactory<Program> factory)
{
    private const int Rounds = 20;

    [Fact]
    public async Task Create_SameFirmwareListTwiceAtOnce_OneSucceedsOtherConflicts()
    {
        for (int round = 0; round < Rounds; round++)
        {
            var firmware = Guid.CreateVersion7();
            await ExecuteAsync(
                "INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc) VALUES (@firmware, @model, '1.0.0', now());",
                new { firmware, model = Guid.CreateVersion7() });

            ErrorOr<CreateFirmwareObjectListCommandResponse>[] results = await Task.WhenAll(
                Task.Run(() => Dispatch(d => d.SendAsync(new CreateFirmwareObjectListCommand(new FirmwareVersionReference(firmware), null)))),
                Task.Run(() => Dispatch(d => d.SendAsync(new CreateFirmwareObjectListCommand(new FirmwareVersionReference(firmware), null)))));

            AssertOneWins(results, round);
        }
    }

    [Fact]
    public async Task Create_SameDeviceIdTwiceAtOnce_OneSucceedsOtherConflicts()
    {
        DeviceModelInternalId model = await DeviceModelAsync();

        for (int round = 0; round < Rounds; round++)
        {
            var deviceId = new DeviceId($"race-{Guid.CreateVersion7()}");

            ErrorOr<CreateDeviceCommandResponse>[] results = await Task.WhenAll(
                Task.Run(() => Dispatch(d => d.SendAsync(new CreateDeviceCommand(deviceId, model)))),
                Task.Run(() => Dispatch(d => d.SendAsync(new CreateDeviceCommand(deviceId, model)))));

            AssertOneWins(results, round);
        }
    }

    private static void AssertOneWins<T>(ErrorOr<T>[] results, int round)
    {
        Assert.True(results.Count(result => !result.IsError) == 1, $"Round {round}: {Describe(results)}");

        Error loser = results.Single(result => result.IsError).FirstError;
        Assert.True(
            loser.Type is ErrorType.Conflict or ErrorType.Validation,
            $"Round {round}: {loser.Type} {loser.Code}: {loser.Description}");
    }

    private static string Describe<T>(ErrorOr<T>[] results) =>
        string.Join("; ", results.Select(result => result.IsError ? $"{result.FirstError.Type} {result.FirstError.Code}" : "success"));

    private async Task<T> Dispatch<T>(Func<ISerginDispatcher, Task<T>> send)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await send(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
    }

    private async Task<DeviceModelInternalId> DeviceModelAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<CreateManufacturerCommandResponse> maker = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"maker-{Guid.CreateVersion7()}"), Address: null));
        Assert.False(maker.IsError);
        var manufacturerId = new ManufacturerId(maker.Value.Id);

        ErrorOr<Versioned<ManufacturerQueryResponse>> loaded = await dispatcher.SendVersionedAsync(new GetManufacturerByIdQueryCommand(manufacturerId));
        ErrorOr<Versioned<AddDeviceModelCommandResponse>> added = await dispatcher.SendVersionedAsync(
            new AddDeviceModelCommand(manufacturerId, new DeviceModelName($"model-{Guid.CreateVersion7()}")), loaded.Value.Version);
        Assert.False(added.IsError);

        return new DeviceModelInternalId(added.Value.Value.Id);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }
}
