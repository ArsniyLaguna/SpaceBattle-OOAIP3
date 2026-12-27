namespace SpaceBattle.Game.Match;

internal sealed class MatchShip
{
    private readonly MatchRules _rules;
    private static readonly OrderedChecks<MatchShip, string> FireChecks = new(
        (static ship => !ship._rules.HasAmmoForShot(ship.Ammo), "no-ammo"),
        (static ship => !ship._rules.IsAxisAligned(ship.HeadingDegrees), "heading"));
    public MatchShip(string player, int team, Cell spawn, MatchRules rules)
    {
        Player = player; Team = team; Spawn = spawn; _rules = rules;
        Respawn();
    }
    public string Player { get; }
    public int Team { get; }
    public Cell Spawn { get; }
    public Cell Position { get; private set; }
    public double HeadingDegrees { get; private set; }
    public int Hull { get; private set; }
    public int Fuel { get; private set; }
    public int Ammo { get; private set; }
    public int Kills { get; private set; }
    public int Deaths { get; private set; }
    public int? DeliveryAt { get; private set; }
    public int SupplyReadyAt { get; private set; }

    public string? Refusal { get; private set; }
    public void BeginAction() => Refusal = null;
    public bool Reject(string reason)
    {
        Refusal = reason;
        return false;
    }

    public PlayerState State() => new(Player, Team, Position, Spawn, HeadingDegrees, Hull, Fuel, Ammo, Kills, Deaths, DeliveryAt, SupplyReadyAt);
    internal void Restore(PlayerState state)
    {
        Guard.Data(!(Player != state.Player || Team != state.Team || Spawn != state.Spawn ||
            state.Position.IsOutside(_rules.Width, _rules.Height) || !double.IsFinite(state.HeadingDegrees) ||
            state.Hull <= 0 || state.Hull > _rules.MaxHull || state.Ammo < 0 || state.Ammo > _rules.MaxAmmo ||
            state.Fuel < 0 || state.Fuel > _rules.MaxFuel || state.Deaths < 0 || state.Kills < 0), "Некорректное состояние корабля.");
        Position = state.Position;
        HeadingDegrees = state.HeadingDegrees;
        Hull = state.Hull;
        Fuel = state.Fuel;
        Ammo = state.Ammo;
        Kills = state.Kills;
        Deaths = state.Deaths;
        DeliveryAt = state.DeliveryAt;
        SupplyReadyAt = state.SupplyReadyAt;
    }

    public void TurnRight() => Rotate(_rules.TurnDegrees);
    public void TurnLeft() => Rotate(-_rules.TurnDegrees);
    private void Rotate(double degrees) => HeadingDegrees = (HeadingDegrees + degrees + 360) % 360;

    private sealed class LinearTarget(MatchShip ship, Cell velocity) : ILinearMovable
    {
        public Cell Position { get => ship.Position; set => ship.Position = value; }
        public Cell Velocity { get; } = velocity;
    }

    public void Move(Cell velocity)
    {
        SpendFuel();
        new LinearMoveCommand(new LinearTarget(this, velocity)).Execute();
    }

    public void RegisterKill() => Kills++;

    public void SpendFuel()
    {
        // Допуск проверяется до контактов. Здесь защищаем инвариант при ошибке вызывающего кода.
        ArgumentOutOfRangeException.ThrowIfLessThan(Fuel, _rules.FuelPerMove);
        Fuel -= _rules.FuelPerMove;
    }
    public bool Fire()
    {
        var refusal = FireChecks.FirstFailure(this);
        if (refusal is not null) return Reject(refusal);
        Ammo -= _rules.AmmoPerShot;
        return true;
    }
    public bool RequestSupply(int time)
    {
        if (!MatchRules.CourierAvailable(DeliveryAt, SupplyReadyAt, time)) return Reject(DeliveryAt.HasValue ? "delivering" : "cooldown");
        DeliveryAt = checked(time + _rules.DeliverySeconds);
        return true;
    }
    internal void CompleteDelivery(int time)
    {
        Fuel = _rules.MaxFuel;
        Ammo = _rules.MaxAmmo;
        StartCooldown(time);
    }

    private void StartCooldown(int time)
    {
        DeliveryAt = null;
        SupplyReadyAt = checked(time + _rules.DeliveryCooldown);
    }
    public bool Damage(int damage, int time)
    {
        Hull = Math.Max(0, Hull - damage);
        if (Hull > 0) return false;
        Deaths++;
        if (DeliveryAt.HasValue) StartCooldown(time);
        return true;
    }
    public void Respawn()
    {
        Position = Spawn;
        HeadingDegrees = ((Team == 0 ? _rules.TeamAInitialHeadingDegrees : _rules.TeamBInitialHeadingDegrees) % 360 + 360) % 360;
        Hull = (int)Math.Floor(_rules.MaxHull * _rules.InitialHullFraction);
        Fuel = (int)Math.Floor(_rules.MaxFuel * _rules.InitialFuelFraction);
        Ammo = (int)Math.Floor(_rules.MaxAmmo * _rules.InitialAmmoFraction);
    }
}
