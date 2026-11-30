namespace SpaceBattle.Game.Match;

internal sealed class MatchShip
{
    private readonly MatchRules _rules;
    public MatchShip(string player, int team, Cell spawn, MatchRules rules)
    {
        Player = player; Team = team; Spawn = spawn; _rules = rules;
        Respawn();
    }
    public string Player { get; }
    public int Team { get; }
    public Cell Spawn { get; }
    public Cell Position { get; set; }
    public Direction Direction { get; private set; }
    public int Hull { get; private set; }
    public int Fuel { get; private set; }
    public int Ammo { get; private set; }
    public int Kills { get; set; }
    public int Deaths { get; private set; }
    public int? DeliveryAt { get; private set; }
    public int SupplyReadyAt { get; private set; }

    public PlayerState State() => new(Player, Team, Position, Spawn, Direction, Hull, Fuel, Ammo, Kills, Deaths, DeliveryAt, SupplyReadyAt);
    public void Turn() => Direction = (Direction)(((int)Direction + 1) % 4);
    public bool SpendFuel()
    {
        if (Fuel < _rules.FuelPerMove) return false;
        Fuel -= _rules.FuelPerMove;
        return true;
    }
    public bool Fire()
    {
        if (Ammo == 0) return false;
        Ammo--;
        return true;
    }
    public bool RequestSupply(int time)
    {
        if (DeliveryAt.HasValue || time < SupplyReadyAt) return false;
        DeliveryAt = checked(time + _rules.DeliverySeconds);
        return true;
    }
    public bool Deliver(int time)
    {
        if (DeliveryAt is null || time < DeliveryAt) return false;
        Fuel = _rules.MaxFuel;
        Ammo = _rules.MaxAmmo;
        DeliveryAt = null;
        SupplyReadyAt = checked(time + _rules.DeliveryCooldown);
        return true;
    }
    public bool Damage(int damage, int time)
    {
        Hull = Math.Max(0, Hull - damage);
        if (Hull > 0) return false;
        Deaths++;
        if (DeliveryAt.HasValue)
        {
            DeliveryAt = null;
            SupplyReadyAt = checked(time + _rules.DeliveryCooldown);
        }
        return true;
    }
    public void Respawn()
    {
        Position = Spawn;
        Direction = Team == 0 ? Direction.East : Direction.West;
        Hull = _rules.MaxHull; // предварительное правило
        Fuel = _rules.MaxFuel / 2;
        Ammo = _rules.MaxAmmo / 2;
    }
}
