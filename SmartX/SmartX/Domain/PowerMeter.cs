using SmartX.Contracts;

namespace SmartX.Domain;

public readonly record struct PowerMeter(int Watts)
{
    public static PowerMeter operator +(PowerMeter left, PowerMeter right) =>
        new(left.Watts + right.Watts);

    public static bool operator >(PowerMeter left, PowerMeter right) =>
        left.Watts > right.Watts;

    public static bool operator <(PowerMeter left, PowerMeter right) =>
        left.Watts < right.Watts;
}
