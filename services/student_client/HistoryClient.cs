using System.Net.Http.Json;
using Contracts;
using Core;

namespace StudentClient;

public class HistoryClient
{
    private readonly HttpClient _http;
    public HistoryClient(HttpClient http) => _http = http;

    public async Task<Guid> CreateSessionAsync(int semesterDays, string strategyName, string lessonsJson)
    {
        var resp = await _http.PostAsJsonAsync("/sessions",
            new CreateSessionRequest(semesterDays, strategyName, lessonsJson));
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<Guid>();
    }

    public async Task<SessionStateDto> GetSessionAsync(Guid id)
    {
        var resp = await _http.GetAsync($"/sessions/{id}");
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<SessionStateDto>())!;
    }

    public async Task<string> GetLessonsAsync(Guid id)
    {
        var resp = await _http.GetAsync($"/sessions/{id}/lessons");
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadAsStringAsync())!;
    }

    public async Task UpdateStateAsync(SessionStateDto st)
        => (await _http.PutAsJsonAsync($"/sessions/{st.SessionId}/state", st)).EnsureSuccessStatusCode();

    public async Task<List<Guid>> GetUnfinishedAsync()
        => (await _http.GetFromJsonAsync<List<Guid>>("/sessions/unfinished")) ?? new();

    public async Task FlushAsync(Guid sessionId, int day, int expected)
    {
        var resp = await _http.PostAsync($"/flush/{sessionId}/{day}?expected={expected}", null);
        resp.EnsureSuccessStatusCode();
    }
}