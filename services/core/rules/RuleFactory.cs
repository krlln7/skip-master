namespace Core;
sealed class RuleFactory
{
    private RuleFactory() { }
    public static RuleFactory Instance { get { return Nested.instance; } }

    private class Nested
    {
        static Nested() { }
        internal static readonly RuleFactory instance = new RuleFactory();
    }
    public static IRule CreateRandom(IRandomSource rng) => rng.Next(0, 4) switch
    {
        0 => new FixedRule { Result = rng.NextDouble() < 0.5 },
        1 => new FifthyRule { Seed = rng.Next(0, int.MaxValue) },
        2 => new ARule(),
        _ => new ABRule(),
    };
}