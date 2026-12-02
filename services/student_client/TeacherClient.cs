using System.Net.Http.Json;

using Contracts;

using Core;

namespace StudentClient;

public class TeacherClient
{
    private readonly HttpClient[] _clients;

    public TeacherClient(HttpClient[] clients) => _clients = clients;

    public async Task<bool> AskAsync(int subject, Guid sessionId, int day, bool wantsToSkip)
    {
        var resp = await _clients[subject].PostAsJsonAsync("/ask",
            new AskRequest(sessionId, day, (Subject)subject, wantsToSkip));
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<AskResponse>())!.Asked;
    }
}