namespace SpaceBattle.Game.Match;

public sealed record PlayerResult(string Player, int Team, int Kills, int Deaths, Cell? LastDeathPosition = null);
