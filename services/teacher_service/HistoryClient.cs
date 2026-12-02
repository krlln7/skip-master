using System.Net.Http.Json;

using Contracts;

using Core;

namespace TeacherService;

public class HistoryClient
{
    private readonly HttpClient _http;
    public HistoryClient(HttpClient http) => _http = http;

    public async Task<bool?> GetYesterdayAsync(Guid sessionId, int day, Subject subject)
    {
        if (day < 0) return null;
        var resp = await _http.GetAsync($"/history/{sessionId}/{day}/{(int)subject}");
        if (!resp.IsSuccessStatusCode) return null;
        var dto = await resp.Content.ReadFromJsonAsync<YesterdayResponse>();
        return dto?.Asked;
    }
}