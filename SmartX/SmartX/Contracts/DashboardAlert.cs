namespace SmartX.Contracts;

public record DashboardAlert(
    string Level,
    string Title,
    string Detail,
    string Value);
