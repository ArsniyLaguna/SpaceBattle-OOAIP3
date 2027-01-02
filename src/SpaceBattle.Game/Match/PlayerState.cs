using System.Text.Json.Serialization;

namespace SpaceBattle.Game.Match;

public sealed record PlayerState(string Player, int Team, Cell Position, Cell Spawn, double HeadingDegrees, int Hull, int Fuel, int Ammo, int Kills, int Deaths, int? DeliveryAt, int SupplyReadyAt, Cell? LastDeathPosition = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    int RespawnUntil = 0);
