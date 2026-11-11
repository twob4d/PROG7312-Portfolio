namespace SmartX.Contracts;

public record DashboardStats(
    int Connected,
    int PacketsPerMinute,
    int ActiveAlerts,
    double MeshHealth);
