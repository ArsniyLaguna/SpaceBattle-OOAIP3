namespace SpaceBattle.Engine;

/// <summary>Возвращает первую причину отказа. Последующие проверки при отказе не выполняются.</summary>
public sealed class OrderedChecks<TInput, TFailure>(params (Predicate<TInput> Rejects, TFailure Failure)[] rules)
    where TFailure : class
{
    private readonly (Predicate<TInput> Rejects, TFailure Failure)[] _rules = rules.ToArray();

    public TFailure? FirstFailure(TInput input) => Array.Find(_rules, rule => rule.Rejects(input)).Failure;
}
