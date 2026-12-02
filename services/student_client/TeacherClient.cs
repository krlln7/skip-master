using System.Net.Http.Json;

using Contracts;

using Core;

namespace StudentClient;

public sealed class TeacherClient : IDisposable
{
    private readonly HttpClient[] _clients;
    public TeacherClient(HttpClient[] clients) => _clients = clients;
    public async Task<bool> AskAsync(int subject, Guid sessionId, int day, bool wantsToSkip, CancellationToken ct = default)
    {
        var response = await _clients[subject].PostAsJsonAsync("/ask",
            new AskRequest(sessionId, day, (Subject)subject, wantsToSkip), ct);
        response.EnsureSuccessStatusCode();
        var dto = await response.Content.ReadFromJsonAsync<AskResponse>(cancellationToken: ct);
        return dto?.Asked ?? throw new InvalidOperationException("Teacher returned an empty response");
    }
    public void Dispose() { foreach (var client in _clients) client.Dispose(); }
}
