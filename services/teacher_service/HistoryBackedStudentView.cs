using Core;

namespace TeacherService;

public sealed class HistoryBackedStudentView : IReadOnlyStudentHistory
{
    private readonly Guid _sessionId;
    private readonly HistoryClient _client;
    private readonly Dictionary<(int, Subject), bool?> _cache = new();

    public HistoryBackedStudentView(Guid sessionId, HistoryClient client)
        => (_sessionId, _client) = (sessionId, client);

    public bool Attended(int day, Subject subject)
    {
        throw new NotImplementedException();
    }

    public bool? WasAsked(int day, Subject subject)
    {
        if (day < 0) return null;
        var key = (day, subject);
        if (_cache.TryGetValue(key, out var v)) return v;
        var r = _client.GetYesterdayAsync(_sessionId, day, subject).GetAwaiter().GetResult();
        _cache[key] = r;
        return r;
    }
}