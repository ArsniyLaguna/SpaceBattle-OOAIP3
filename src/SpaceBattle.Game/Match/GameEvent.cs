namespace SpaceBattle.Game.Match;

public sealed record GameEvent(double Second, string Kind, string? Player, Cell Position);
