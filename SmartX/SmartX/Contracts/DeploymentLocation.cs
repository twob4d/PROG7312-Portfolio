namespace SmartX.Contracts;

public static class DeploymentLocation
{
    public const string FacilityName = "Smart-X Campus";
    public const int MaximumSegments = 12;

    public static string[] Parse(string? location)
    {
        if (string.IsNullOrWhiteSpace(location) || location.Trim().Length > 120)
            throw new ArgumentException("Deployment location must contain 1–120 characters.");
        // Read older saved paths while using a plain hyphen for all new locations.
        string plain = location.Replace(" \u00B7 ", " - ").Replace("\u00B7", " - ");
        string[] segments = plain.Split(" - ", StringSplitOptions.None)
            .Select(segment => segment.Trim()).ToArray();
        if (segments[0].Equals(FacilityName, StringComparison.OrdinalIgnoreCase)) segments = segments[1..];
        if (segments.Length is < 1 or > MaximumSegments)
            throw new ArgumentException($"Enter a zone and up to {MaximumSegments - 1} sub-zones within {FacilityName}.");
        if (segments.Any(segment => segment.Length is < 1 or > 80 || segment is "." or ".." ||
                segment.Any(c => char.IsControl(c) || c is '/' or '\\' or '>' or '→')))
            throw new ArgumentException("Use non-empty location names separated by ' - ', for example Hydroponics - Zone 03. Empty parts, slashes and control characters are not allowed.");
        if (segments.Distinct(StringComparer.OrdinalIgnoreCase).Count() != segments.Length ||
            segments.Any(segment => segment.Equals(FacilityName, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A location path cannot repeat one of its parent locations.");
        return segments;
    }

    public static string Normalize(string location) => string.Join(" - ", Parse(location));
}
