using System.Security.Cryptography;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The one readiness rule, with no database: under each standard, the first check a profile fails is its pending reason, the
/// keys count when the profile holds them or inherits them from its model, and a deriving standard settles the title.
/// </summary>
public class DeviceProfileReadinessTests
{
    private const string Fid2Name = "SRG0010710000001";

    private static readonly SystemTitle enteredTitle = new([1, 2, 3, 4, 5, 6, 7, 8]);

    [Fact]
    public void Generic_NoName_PendingNoName()
    {
        DeviceProfile profile = Open(name: null);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, null, DeviceStandards.Generic, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.NoName, null), result);
    }

    [Fact]
    public void Fid2_NoName_PendingNoName_TitleNull()
    {
        DeviceProfile profile = Open(name: null);
        profile.EnterSystemTitle(enteredTitle);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, Fid2Model(), DeviceStandards.Fid2, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.NoName, null), result);
    }

    [Fact]
    public void Generic_NoTitle_PendingNoSystemTitle()
    {
        DeviceProfile profile = Open(new LogicalDeviceName("meter-7"));
        profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, null, DeviceStandards.Generic, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.NoSystemTitle, null), result);
    }

    [Fact]
    public void Generic_InvalidName_PendingNameInvalid_KeepsTheStoredTitle()
    {
        DeviceProfile profile = Open(new LogicalDeviceName("Zähler"));
        profile.EnterSystemTitle(enteredTitle);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, null, DeviceStandards.Generic, derivedTitleHeldByOther: false);

        Assert.Equal(
            new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.NameInvalidForStandard, enteredTitle), result);
    }

    [Fact]
    public void Fid2_InvalidName_PendingNameInvalid()
    {
        DeviceProfile profile = Open(new LogicalDeviceName("meter-7"));
        profile.EnterSystemTitle(enteredTitle);
        DeviceModelProfile model = Fid2Model(withKeys: true);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, model, DeviceStandards.Fid2, derivedTitleHeldByOther: false);

        Assert.Equal(
            new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.NameInvalidForStandard, null), result);
    }

    [Fact]
    public void Fid2_TitleHeld_PendingSystemTitleInUse_TitleNull()
    {
        DeviceProfile profile = Open(new LogicalDeviceName(Fid2Name));
        DeviceModelProfile model = Fid2Model(withKeys: true);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, model, DeviceStandards.Fid2, derivedTitleHeldByOther: true);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.SystemTitleInUse, null), result);
    }

    [Fact]
    public void Fid2_KeyMissing_CarriesTheDerivedTitle()
    {
        var name = new LogicalDeviceName(Fid2Name);
        DeviceProfile profile = Open(name);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, Fid2Model(), DeviceStandards.Fid2, derivedTitleHeldByOther: false);

        Assert.Equal(
            new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.KeyMissing, Fid2Standard.Derive(name)), result);
    }

    [Fact]
    public void Generic_AKeyMissing_PendingKeyMissing()
    {
        DeviceProfile profile = Open(new LogicalDeviceName("meter-7"));
        profile.EnterSystemTitle(enteredTitle);
        profile.SetKeys(NewKey(), NewKey(), master: null, model: null);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, null, DeviceStandards.Generic, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.KeyMissing, enteredTitle), result);
    }

    [Fact]
    public void InheritedKeys_CountAsSet()
    {
        var name = new LogicalDeviceName(Fid2Name);
        DeviceProfile profile = Open(name);
        DeviceModelProfile model = Fid2Model(withKeys: true);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, model, DeviceStandards.Fid2, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Ready, null, Fid2Standard.Derive(name)), result);
    }

    [Fact]
    public void OwnKeyWinsOverModel()
    {
        DeviceProfile profile = Open(new LogicalDeviceName(Fid2Name));
        DeviceModelProfile model = Fid2Model(withKeys: true);
        DeviceKey own = NewKey();

        profile.SetKeys(own, authentication: null, master: null, model);

        Assert.Equal(own, profile.EffectiveKey(DeviceKeyKind.Encryption, model));
        Assert.Equal(model.DefaultKey(DeviceKeyKind.Authentication), profile.EffectiveKey(DeviceKeyKind.Authentication, model));
        Assert.Null(profile.EffectiveKey(DeviceKeyKind.Master, model: null));
    }

    [Fact]
    public void EffectiveConnectionProfile_OwnThenModels()
    {
        DeviceProfile profile = Open(name: null);
        DeviceModelProfile model = Fid2Model();
        var modelsProfile = new ConnectionProfileId(Guid.CreateVersion7());
        var own = new ConnectionProfileId(Guid.CreateVersion7());
        model.Update(DeviceStandardCode.Fid2, modelsProfile);

        Assert.Equal(modelsProfile, profile.EffectiveConnectionProfileId(model, expectedFirmware: null));
        Assert.Null(profile.EffectiveConnectionProfileId(model: null, expectedFirmware: null));

        profile.UseConnectionProfile(own);
        Assert.Equal(own, profile.EffectiveConnectionProfileId(model, expectedFirmware: null));
    }

    [Fact]
    public void Generic_AllPresent_Ready()
    {
        DeviceProfile profile = Open(new LogicalDeviceName("meter-7"));
        profile.EnterSystemTitle(enteredTitle);
        profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, null, DeviceStandards.Generic, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Ready, null, enteredTitle), result);
    }

    [Fact]
    public void AllPresent_Ready()
    {
        var name = new LogicalDeviceName(Fid2Name);
        DeviceProfile profile = Open(name);
        profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);

        DeviceProfileReadinessResult result = DeviceProfileReadiness.Evaluate(profile, Fid2Model(), DeviceStandards.Fid2, derivedTitleHeldByOther: false);

        Assert.Equal(new DeviceProfileReadinessResult(DeviceProfileStatus.Ready, null, Fid2Standard.Derive(name)), result);
    }

    [Fact]
    public void ApplyReadiness_SetsTheTitleOnlyUnderADerivingStandard()
    {
        DeviceProfile profile = Open(new LogicalDeviceName(Fid2Name));
        profile.EnterSystemTitle(enteredTitle);
        profile.ClearDomainEvents();

        profile.ApplyReadiness(new DeviceProfileReadinessResult(DeviceProfileStatus.Pending, DeviceProfilePendingReason.KeyMissing, null), standardDerivesTitle: false);
        Assert.Equal(enteredTitle, profile.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Pending, profile.Status);
        Assert.Equal(DeviceProfilePendingReason.KeyMissing, profile.PendingReason);

        profile.ApplyReadiness(new DeviceProfileReadinessResult(DeviceProfileStatus.Ready, null, null), standardDerivesTitle: true);
        Assert.Null(profile.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Ready, profile.Status);
        Assert.Null(profile.PendingReason);

        // Readiness is applied inside a save: it raises nothing, so it cannot start another round of itself.
        Assert.Empty(profile.DomainEvents);
    }

    [Fact]
    public void EveryMutator_RaisesDeviceProfileChanged()
    {
        DeviceProfile profile = Open(name: null);
        Assert.IsType<DeviceProfileChanged>(Assert.Single(profile.DomainEvents));

        AssertRaises(profile, p => p.Rename(new LogicalDeviceName(Fid2Name)));
        AssertRaises(profile, p => p.EnterSystemTitle(enteredTitle));
        AssertRaises(profile, p => p.UseConnectionProfile(null));
        AssertRaises(profile, p => p.SetKeys(NewKey(), null, null, model: null));
        AssertRaises(profile, p => p.ClearKey(DeviceKeyKind.Encryption, model: null));
        AssertRaises(profile, p => p.MoveToModel(new DeviceModelReference(Guid.CreateVersion7()), null, null));

        profile.ClearDomainEvents();
        profile.ForgetPushCounterIfInheriting(encryptionChanged: true, authenticationChanged: true);
        Assert.Empty(profile.DomainEvents);
    }

    private static void AssertRaises(DeviceProfile profile, Action<DeviceProfile> change)
    {
        profile.ClearDomainEvents();
        change(profile);
        DeviceProfileChanged raised = Assert.IsType<DeviceProfileChanged>(Assert.Single(profile.DomainEvents));
        Assert.Equal(profile.Id, raised.ProfileId);
    }

    private static DeviceProfile Open(LogicalDeviceName? name)
        => DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), new DeviceModelReference(Guid.CreateVersion7()), name);

    private static DeviceModelProfile Fid2Model(bool withKeys = false)
    {
        var model = DeviceModelProfile.Open(new DeviceModelReference(Guid.CreateVersion7()), DeviceStandardCode.Fid2);

        if (withKeys)
        {
            model.SetDefaultKeys(NewKey(), NewKey(), NewKey());
        }

        return model;
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));
}
