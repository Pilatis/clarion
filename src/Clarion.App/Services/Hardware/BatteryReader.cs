using System.Windows.Forms;
using Clarion.Core.Hardware;

namespace Clarion.App.Services.Hardware;

/// <summary>Lê a bateria do notebook. Computador de mesa não tem e devolve nulo.</summary>
internal static class BatteryReader
{
    public static BatteryStatus? Read()
    {
        var power = SystemInformation.PowerStatus;
        if (power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery) || power.BatteryChargeStatus == BatteryChargeStatus.Unknown)
        {
            return null;
        }

        var charge = power.BatteryLifePercent is >= 0 and <= 1 ? (int?)Math.Round(power.BatteryLifePercent * 100) : null;
        return new BatteryStatus(
            Sum("SELECT DesignedCapacity FROM BatteryStaticData", "DesignedCapacity"),
            Sum("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "FullChargedCapacity"),
            (int?)Highest("SELECT CycleCount FROM BatteryCycleCount", "CycleCount"),
            charge);
    }

    /// <summary>Alguns notebooks têm duas baterias: juntas, valem como uma.</summary>
    private static long Sum(string wql, string field)
    {
        var total = 0L;
        Wmi.Query(wql, item => total += item.Number(field) ?? 0, Wmi.Hardware);
        return total;
    }

    private static long? Highest(string wql, string field)
    {
        long? highest = null;
        Wmi.Query(wql, item => highest = Math.Max(highest ?? 0, item.Number(field) ?? 0), Wmi.Hardware);
        return highest;
    }
}
