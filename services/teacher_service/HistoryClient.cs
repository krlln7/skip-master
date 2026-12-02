using Contracts;

using Core;

namespace TeacherService;

public sealed class HistoryClient
{
    private readonly HttpClient _http;
    public HistoryClient(HttpClient http) => _http = http;

    public async Task<LessonSnapshot> GetLessonAsync(Guid sessionId, Subject subject, CancellationToken ct)
    {
        var response = await _http.GetAsync($"/sessions/{sessionId}/lessons", ct);
        response.EnsureSuccessStatusCode();
        var snapshots = await response.Content.ReadFromJsonAsync<LessonSnapshot[]>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Session has no persisted lesson snapshots");
        return snapshots.Single(x => x.Subject == (int)subject);
    }

    public async Task<IReadOnlyDictionary<Subject, YesterdayResponse>> GetDayAsync(
        Guid sessionId, int day, CancellationToken ct)
    {
        var tasks = Enum.GetValues<Subject>().Select(async subject =>
        {
            var response = await _http.GetAsync($"/history/{sessionId}/{day}/{(int)subject}", ct);
            response.EnsureSuccessStatusCode();
            var dto = await response.Content.ReadFromJsonAsync<YesterdayResponse>(cancellationToken: ct)
                ?? new YesterdayResponse(null, null);
            return (subject, value: dto);
        });

        var values = await Task.WhenAll(tasks);
        return values.ToDictionary(x => x.subject, x => x.value);
    }
}

