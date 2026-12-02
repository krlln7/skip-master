using System.Net.Http.Json;

using Contracts;

using Core;

namespace StudentClient;

public sealed class HistoryClient
{
    private readonly HttpClient _http;
    public HistoryClient(HttpClient http) => _http = http;

    public async Task<Guid> CreateSessionAsync(int days, string strategy, string lessonsJson)
    {
        var response = await _http.PostAsJsonAsync("/sessions", new CreateSessionRequest(days, strategy, lessonsJson));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>())!;
    }
    public async Task<SessionStateDto> GetSessionAsync(Guid id)
    {
        var response = await _http.GetAsync($"/sessions/{id}"); response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SessionStateDto>())!;
    }
    public async Task<string> GetLessonsAsync(Guid id)
    {
        var response = await _http.GetAsync($"/sessions/{id}/lessons"); response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
    public async Task UpdateStateAsync(SessionStateDto state)
    {
        var response = await _http.PutAsJsonAsync($"/sessions/{state.SessionId}/state", state);
        response.EnsureSuccessStatusCode();
    }
    public async Task<List<Guid>> GetUnfinishedAsync() =>
        await _http.GetFromJsonAsync<List<Guid>>("/sessions/unfinished") ?? new();

    public async Task<IReadOnlyDictionary<Subject, bool?>> GetDayAsync(Guid sessionId, int day, CancellationToken ct = default)
    {
        var tasks = Enum.GetValues<Subject>().Select(async subject =>
        {
            var response = await _http.GetAsync($"/history/{sessionId}/{day}/{(int)subject}", ct);
            response.EnsureSuccessStatusCode();
            var dto = await response.Content.ReadFromJsonAsync<YesterdayResponse>(cancellationToken: ct);
            return (subject, value: dto?.Asked);
        });
        var values = await Task.WhenAll(tasks);
        return values.ToDictionary(x => x.subject, x => x.value);
    }

    public async Task CompleteDayAsync(Guid sessionId, int day, int expected, CancellationToken ct = default)
    {
        var response = await _http.PostAsync($"/days/{sessionId}/{day}/complete?expected={expected}", null, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<DayCompletionResponse>(cancellationToken: ct);
        if (result is null || result.StoredResults < expected)
            throw new InvalidOperationException($"History barrier failed for day {day}");
    }
}
