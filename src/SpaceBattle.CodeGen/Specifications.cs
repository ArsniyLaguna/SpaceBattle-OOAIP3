namespace SpaceBattle.CodeGen;

internal sealed record ActionSpec(string Action, int Code, string Role, string Method,
        string AdapterParams, string AdapterArgs, IReadOnlyList<EffectSpec> Effects);
internal sealed record EffectSpec(string Verb, string Receiver, IReadOnlyList<string> Args, string? When);
internal sealed record RuleStageSpec(string Name, string? When);
