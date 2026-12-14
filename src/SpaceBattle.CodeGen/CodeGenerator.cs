namespace SpaceBattle.CodeGen;

/// <summary>Согласует проверку спецификаций, генерацию и запись файлов.</summary>
public sealed class CodeGenerator
{
    private readonly Action<IReadOnlyList<RuleStageSpec>> _validatePipeline;

    public CodeGenerator() : this(MatchPipelineValidator.Validate) { }

    public CodeGenerator(Action<IReadOnlyList<RuleStageSpec>> validatePipeline) =>
        _validatePipeline = validatePipeline ?? throw new ArgumentNullException(nameof(validatePipeline));

    /// <summary>Читает спецификации и шаблоны и возвращает все файлы, не записывая их на диск.</summary>
    public IReadOnlyDictionary<string, string> Generate(string templateDirectory, string specificationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(specificationPath);
        var rulesPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(specificationPath))!, "rules.json");
        var actions = SpecificationValidator.Actions(SpecificationReader.Read(specificationPath));
        var stages = SpecificationValidator.Rules(SpecificationReader.Read(rulesPath));
        _validatePipeline(stages);
        return TemplateRenderer.Render(actions, stages,
            name => File.ReadAllText(Path.Combine(templateDirectory, name)));
    }

    /// <summary>Сначала проверяет всю спецификацию и шаблоны, затем записывает файлы.</summary>
    public void Write(string templateDirectory, string outputDirectory, string specificationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        var files = Generate(templateDirectory, specificationPath);
        GeneratedFileWriter.Write(outputDirectory, files);
    }
}
