namespace SpaceBattle.Game.Match;

public sealed record GameEvent(int Second, string Kind, string? Player, Cell Position);
