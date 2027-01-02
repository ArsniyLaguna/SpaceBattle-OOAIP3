namespace SpaceBattle.CodeGen;

internal static class MatchPipelineValidator
{
    internal static void Validate(IReadOnlyList<RuleStageSpec> stages)
    {
        SpecificationFields.Require(stages.All(stage => stage.Name != "Run"), "Этап Run вызовет повторный запуск такта.");
        // Порядок и условия обязательных этапов — контракт игрового такта, а не изменяемые игровые параметры.
        RuleStageSpec[] required = [
            new("ExecuteOrders", null), new("AdvanceProjectiles", null), new("TickClock", null),
            new("ApplyMeteor", "tick.MeteorDue"),
            new("DeliverSupplies", null), new("RecordResult", "tick.TimeExpired")];
        var actualRequired = stages.Where(stage => required.Any(requiredStage => requiredStage.Name == stage.Name));
        SpecificationFields.Require(actualRequired.SequenceEqual(required), "Обязательные этапы матча должны присутствовать в правильном порядке и с заданными условиями.");
    }
}
