using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>A protected value is opened only to be sent, and a secret in an answer is hidden before it is stored.</summary>
public sealed class CosemWorkSecretsTests
{
    private const string Dcu = "goldcard-dcu";
    private const string PasswordObis = "0-0:96.50.30.255";
    private const string Secret = "S3cretS3cret";
    private const string Clear = $"<String Value=\"{Secret}\" />";

    private readonly CosemWorkSecrets secrets = TestCosemSecrets.Create();

    [Fact]
    public void A_protected_value_is_opened_to_be_sent()
    {
        CosemWork work = Work(CosemOperation.Set, PasswordObis, Dcu) with { ValueXml = TestCosemSecrets.Protector.Protect(Clear), ValueIsProtected = true };

        CosemWork? opened = secrets.Open(work);

        Assert.Equal(Clear, opened?.ValueXml);
        Assert.DoesNotContain(Secret, work.ValueXml, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, opened!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_protected_elsewhere_is_not_opened()
        => Assert.Null(secrets.Open(Work(CosemOperation.Set, PasswordObis, Dcu) with { ValueXml = Clear, ValueIsProtected = true }));

    [Fact]
    public void A_plain_value_is_sent_as_it_is()
    {
        CosemWork work = Work(CosemOperation.Set, "0-0:96.50.25.255", Dcu) with { ValueXml = Clear };

        Assert.Same(work, secrets.Open(work));
    }

    [Theory]
    [InlineData(PasswordObis)]
    [InlineData("0.0.96.50.30.255")]
    public void A_secret_answer_is_hidden(string obis)
    {
        CosemSendResult stored = secrets.Hide(Work(CosemOperation.Get, obis, Dcu), new CosemSendResult(true, null, Clear, null));

        Assert.Equal(new CosemSendResult(true, null, "<Hidden />", null), stored);
    }

    [Fact]
    public void An_answer_of_another_form_is_not_stored()
    {
        CosemSendResult stored = secrets.Hide(
            Work(CosemOperation.Get, PasswordObis, Dcu), new CosemSendResult(true, null, "<Structure Qty=\"01\"><String Value=\"S3cretS3cret\" /></Structure>", null));

        Assert.Equal(new CosemSendResult(false, null, null, DeviceProfileTexts.CosemSecretUnreadable.Default), stored);
    }

    [Theory]
    [InlineData("0-0:96.50.25.255", Dcu)]
    [InlineData("0-0:1.2.3.255", Dcu)]
    [InlineData(PasswordObis, "fid2")]
    [InlineData(PasswordObis, null)]
    public void An_answer_without_secrets_is_stored_as_it_came(string obis, string? standard)
    {
        var result = new CosemSendResult(true, null, Clear, null);

        Assert.Same(result, secrets.Hide(Work(CosemOperation.Get, obis, standard), result));
    }

    [Fact]
    public void A_refusal_is_stored_as_it_came()
    {
        var refused = new CosemSendResult(false, "ReadWriteDenied", null, null);

        Assert.Same(refused, secrets.Hide(Work(CosemOperation.Get, PasswordObis, Dcu), refused));
    }

    [Theory]
    [InlineData(Dcu, true)]
    [InlineData("fid2", false)]
    [InlineData("generic", false)]
    [InlineData(null, false)]
    public void Frames_are_logged_unless_the_device_has_secrets(string? standard, bool withheld)
        => Assert.Equal(withheld, secrets.WithholdsFrames(Work(CosemOperation.Get, "0-0:96.1.0.255", standard)));

    private static CosemWork Work(CosemOperation operation, string obis, string? standard) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "DCU", operation, 1, obis, 2, null, Standard: standard);
}
