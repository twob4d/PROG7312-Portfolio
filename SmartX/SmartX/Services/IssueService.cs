using SmartX.Contracts;

namespace SmartX.Services;

public sealed class IssueService
{
    private readonly object _sync = new();
    private readonly List<GatewayIssue> _issues = [];

    public int OpenCount { get { lock (_sync) return _issues.Count(issue => issue.Status == "Open"); } }

    public GatewayIssue Add(string title)
    {
        var issue = new GatewayIssue(Guid.NewGuid(), title.Trim(), "Open", DateTimeOffset.UtcNow);
        lock (_sync) _issues.Insert(0, issue);
        return issue;
    }
}
