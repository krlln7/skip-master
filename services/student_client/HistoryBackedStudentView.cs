using System.Net.Http.Json;

using Contracts;

using Core;

namespace StudentClient;

public sealed class HistoryBackedStudentView : IReadOnlyStudentHistory
{
    private readonly Guid _sessionId;
    private readonly HttpClient _http;
    private readonly Dictionary<(int, Subject), bool?> _cache = new();
    private readonly IReadOnlyDictionary<Subject, bool?> _previous;

    public HistoryBackedStudentView(IReadOnlyDictionary<Subject, bool?> previous)
    {
        _previous = previous;
    }

    public HistoryBackedStudentView(Guid sessionId, HttpClient http)
        => (_sessionId, _http) = (sessionId, http);

    public bool Attended(int day, Subject subject)
    {
        throw new NotImplementedException();
    }

    public bool? WasAsked(int day, Subject subject)
    {
        if (day < 0) return null;
        var key = (day, subject);
        if (_cache.TryGetValue(key, out var v)) return v;
        var dto = _http.GetFromJsonAsync<YesterdayResponse>(
            $"/history/{_sessionId}/{day}/{(int)subject}").GetAwaiter().GetResult();
        _cache[key] = dto?.Asked;
        return dto?.Asked;
    }
}