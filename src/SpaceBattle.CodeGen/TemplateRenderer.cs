namespace SpaceBattle.CodeGen;

internal static class TemplateRenderer
{
    private static readonly string[] PerActionTemplates = ["Adapter", "Command", "Registration"];

    public static IReadOnlyDictionary<string, string> Render(
        IReadOnlyList<ActionSpec> actions, IReadOnlyList<RuleStageSpec> stages, Func<string, string> read)
    {
        var templates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in PerActionTemplates)
            templates.Add(name, read(name + ".txt"));
        var effectTemplate = read("Effect.txt");
        var enumTemplate = read("Enum.txt");
        var mappingTemplate = read("Mapping.txt");
        var pipelineTemplate = read("Pipeline.txt");

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            foreach (var (name, template) in templates)
            {
                var content = Replace(template, action, effectTemplate);
                EnsureNoPlaceholders(content, name);
                result.Add(action.Action + "." + name + ".g.cs", content);
            }
        }

        var enumContent = enumTemplate.Replace("{{Members}}", string.Join(", ", actions.Select(action => $"{action.Action} = {action.Code}")), StringComparison.Ordinal);
        EnsureNoPlaceholders(enumContent, "Enum");
        result.Add("PlayerActions.g.cs", enumContent);

        var services = new SortedSet<string>(StringComparer.Ordinal);
        var registrations = string.Join("\n        ", actions.Select(action =>
        {
            var arguments = action.Parameters.Select(parameter =>
            {
                if (parameter == action.Argument) return "InputArgument(args)";
                var type = parameter.Type;
                var resolve = $"scope.Resolve<{type}>(nameof({type}))";
                services.Add(resolve);
                return resolve;
            });
            return $"root.RegisterFactory<ICommand>(\"command.{action.Action}\", (scope, args) => {action.Action}Registration.Create({string.Join(", ", arguments)}));";
        }));
        var mappingContent = mappingTemplate
            .Replace("{{InputType}}", actions[0].Argument.Type, StringComparison.Ordinal)
            .Replace("{{Registrations}}", registrations, StringComparison.Ordinal)
            .Replace("{{Dependencies}}", string.Join("\n        ", services.Select(service => $"_ = {service};")), StringComparison.Ordinal);
        EnsureNoPlaceholders(mappingContent, "Mapping");
        result.Add("ActionCommands.g.cs", mappingContent);

        var scheduledSteps = string.Join(",\n        ", stages.Select(stage => stage.When is null
            ? $"static tick => tick.{stage.Name}()"
            : $"When(static tick => {stage.When}, static tick => tick.{stage.Name}())"));
        var steps = string.Join("\n        ", stages.Select(stage => stage.When is null
            ? $"tick.{stage.Name}();"
            : $"if ({stage.When}) tick.{stage.Name}();"));
        var pipeline = pipelineTemplate
            .Replace("{{ScheduledSteps}}", scheduledSteps, StringComparison.Ordinal)
            .Replace("{{Steps}}", steps, StringComparison.Ordinal);
        EnsureNoPlaceholders(pipeline, "Pipeline");
        result.Add("MatchPipeline.g.cs", pipeline);
        return result;
    }

    private static void EnsureNoPlaceholders(string content, string template)
    {
        SpecificationFields.Require(!(content.Contains("{{", StringComparison.Ordinal) || content.Contains("}}", StringComparison.Ordinal)), $"Неизвестный заполнитель в {template}.txt.");
    }

    private static string Replace(string template, ActionSpec action, string effectTemplate) => template
        .Replace("{{Action}}", action.Action, StringComparison.Ordinal)
        .Replace("{{Role}}", action.Role, StringComparison.Ordinal)
        .Replace("{{Method}}", action.Method, StringComparison.Ordinal)
        .Replace("{{AdapterParams}}", action.AdapterParams, StringComparison.Ordinal)
        .Replace("{{AdapterArgs}}", string.Join(", ", action.Parameters.Select(parameter => parameter.Name)), StringComparison.Ordinal)
        .Replace("{{Effects}}", RenderEffects(action, effectTemplate), StringComparison.Ordinal);

    private static string RenderEffects(ActionSpec action, string template)
    {
        var lines = action.Effects.Select(effect => RenderEffect(effect, template)).ToArray();
        return string.Join("\n        ", lines);
    }

    private static string RenderEffect(EffectSpec effect, string template)
    {
        var guard = string.IsNullOrEmpty(effect.When) ? "" : $"if ({effect.When}) ";
        return template
            .Replace("{{Guard}}", guard, StringComparison.Ordinal)
            .Replace("{{Receiver}}", effect.Receiver, StringComparison.Ordinal)
            .Replace("{{Verb}}", effect.Verb, StringComparison.Ordinal)
            .Replace("{{Args}}", string.Join(", ", effect.Args), StringComparison.Ordinal);
    }
}
