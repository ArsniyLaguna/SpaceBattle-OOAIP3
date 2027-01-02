namespace SpaceBattle.Game.Match;

public sealed record MatchResult(int ScoreA, int ScoreB, IReadOnlyList<PlayerResult> Players)
{
    private readonly IReadOnlyList<GameEvent>? _finalEvents;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<GameEvent>? FinalEvents
    {
        get => _finalEvents;
        init => _finalEvents = value?.ToList().AsReadOnly();
    }
    public MeteorImpact? FinalMeteor { get; init; }
    public int? Winner => SelectOutcome<int?>(0, 1, null);

    public T SelectOutcome<T>(T teamA, T teamB, T draw) => ScoreA.CompareTo(ScoreB) switch
    {
        > 0 => teamA,
        < 0 => teamB,
        _ => draw
    };
}
