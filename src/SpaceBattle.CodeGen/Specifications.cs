namespace SpaceBattle.CodeGen;

internal sealed record ActionSpec(string Action, int Code, string Role, string Method,
    AdapterParameter Argument, string AdapterParams, IReadOnlyList<AdapterParameter> Parameters, IReadOnlyList<EffectSpec> Effects);

internal sealed record AdapterParameter(string Type, string Name);

internal sealed record EffectSpec(string Verb, string Receiver, IReadOnlyList<string> Args, string? When);
public sealed record RuleStageSpec(string Name, string? When);
