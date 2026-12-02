using Core;

namespace TeacherService;

public sealed class HistoryBackedStudentView : IReadOnlyStudentHistory
{
    private readonly IReadOnlyDictionary<Subject, bool?> _asked;
    public HistoryBackedStudentView(IReadOnlyDictionary<Subject, bool?> asked) => _asked = asked;
    public bool Attended(int day, Subject subject) => throw new NotSupportedException(
        "this service stores question results only");
    public bool? WasAsked(int day, Subject subject) => day < 0 ? null :
        (_asked.TryGetValue(subject, out var value) ? value : null);
}
