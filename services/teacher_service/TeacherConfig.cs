using Core;

namespace TeacherService;

public class TeacherConfig
{
    public Subject Subject { get; set; }
    public string Rule { get; set; } = "FixedRule";
    public bool FixedResult { get; set; }
    public Subject? A { get; set; }
    public Subject? B { get; set; }
    public int Seed { get; set; }
}