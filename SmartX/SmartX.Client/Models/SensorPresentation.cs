namespace SmartX.Client.Models;

public static class SensorPresentation
{
    public static string Initial(string category) => category switch
    {
        "Environment" => "E",
        "Power" => "P",
        "Actuator" => "A",
        "Security" => "S",
        _ => "D"
    };
}
