namespace SpaceBattle.CodeGen;

internal static class MatchPipelineValidator
{
    internal static void Validate(IReadOnlyList<RuleStageSpec> stages)
    {
        // Порядок и условия обязательных этапов — контракт игрового такта, а не изменяемые игровые параметры.
        RuleStageSpec[] required = [
            new("ExecuteOrders", null), new("AdvanceProjectiles", null), new("TickClock", null),
            new("ApplyMeteor", "tick.Elapsed % tick.Rules.MeteorInterval == 0"),
            new("DeliverSupplies", null), new("RecordResult", "tick.Elapsed == tick.Rules.Duration")];
        var actualRequired = stages.Where(stage => required.Any(requiredStage => requiredStage.Name == stage.Name));
        if (!actualRequired.SequenceEqual(required))
            throw new InvalidDataException("Обязательные этапы матча должны присутствовать в правильном порядке и с заданными условиями.");
    }
}
