namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>FID2 device type codes (Package 1 §4.1.1 and Table 11).</summary>
public enum MeterType
{
    SinglePhase = 1,
    ThreePhaseDirect = 3,
    ThreePhaseCt = 4,
    ThreePhaseCtPt = 5,
}
