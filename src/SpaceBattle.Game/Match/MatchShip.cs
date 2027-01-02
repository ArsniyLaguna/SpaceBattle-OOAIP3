namespace SpaceBattle.Game.Match;

internal sealed class MatchShip
{
    private readonly MatchRules _rules;
    private static readonly OrderedChecks<MatchShip, string> FireChecks = new(
        (static ship => !ship._rules.HasAmmoForShot(ship.Ammo), "no-ammo"),
        (static ship => !ship._rules.IsAxisAligned(ship.HeadingDegrees), "heading"));
    private readonly double _initialHeading;

    public MatchShip(string player, int team, Cell spawn, double heading, MatchRules rules)
    {
        Player = player; Team = team; Spawn = spawn; _rules = rules;
        _initialHeading = (heading % 360 + 360) % 360;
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
    public Cell? LastDeathPosition { get; private set; }
    public int Deaths { get; private set; }
    public int? DeliveryAt { get; private set; }
    public int SupplyReadyAt { get; private set; }
    private int RespawnUntil { get; set; }
    public bool IsRespawning(int elapsed) => elapsed < RespawnUntil;

    public string? Refusal { get; private set; }
    public void BeginAction() => Refusal = null;
    public bool Reject(string reason)
    {
        Refusal = reason;
        return false;
    }

    public PlayerState State() => new(Player, Team, Position, Spawn, HeadingDegrees, Hull, Fuel, Ammo, Kills, Deaths, DeliveryAt, SupplyReadyAt, LastDeathPosition, RespawnUntil);
    internal void Restore(PlayerState state)
    {
        const string invalid = "Некорректное состояние корабля.";
        Guard.Data((Player, Team, Spawn) == (state.Player, state.Team, state.Spawn), invalid);
        Guard.Data(state.Position.IsOnMap(_rules.Width, _rules.Height), invalid);
        Guard.Data(double.IsFinite(state.HeadingDegrees), invalid);
        Guard.Data(state is { Hull: > 0, Ammo: >= 0, Fuel: >= 0, Deaths: >= 0, Kills: >= 0 }, invalid);
        Guard.Data(state.Hull <= _rules.MaxHull && state.Ammo <= _rules.MaxAmmo && state.Fuel <= _rules.MaxFuel, invalid);
        Position = state.Position;
        HeadingDegrees = state.HeadingDegrees;
        Hull = state.Hull;
        Fuel = state.Fuel;
        Ammo = state.Ammo;
        Kills = state.Kills;
        Deaths = state.Deaths;
        LastDeathPosition = state.LastDeathPosition;
        DeliveryAt = state.DeliveryAt;
        SupplyReadyAt = state.SupplyReadyAt;
        RespawnUntil = state.RespawnUntil;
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
    // Отказ и все последствия успешного приказа обрабатываются вместе.
    internal void Perform(string? refusal, Action execute)
    {
        Refusal = refusal;
        if (refusal is null) execute();
    }

    public void Fire(int elapsed, Action launch) => Perform(IsRespawning(elapsed) ? "respawning" : FireChecks.FirstFailure(this), () =>
    {
        Ammo -= _rules.AmmoPerShot;
        launch();
    });

    public void RequestSupply(MatchWorld world) =>
        Perform(MatchRules.SupplyRefusal(DeliveryAt, SupplyReadyAt, world.Elapsed), () =>
        {
            DeliveryAt = checked(world.Elapsed + _rules.Ticks(_rules.DeliverySeconds));
            world.Log("supply-requested", this);
        });

    internal void CompleteDelivery(int time)
    {
        Fuel = _rules.MaxFuel;
        Ammo = _rules.MaxAmmo;
        StartCooldown(time);
    }

    private void StartCooldown(int time)
    {
        DeliveryAt = null;
        SupplyReadyAt = checked(time + _rules.Ticks(_rules.DeliveryCooldown));
    }
    public void TakeDamage(int damage) => Hull = Math.Max(0, Hull - damage);

    public void RegisterDeath(int time, int tick)
    {
        LastDeathPosition = Position;
        RespawnUntil = checked(tick + _rules.Ticks(MatchRules.RespawnSeconds));
        Deaths++;
        if (DeliveryAt.HasValue) StartCooldown(time);
    }

    public void Respawn()
    {
        Position = Spawn;
        HeadingDegrees = _initialHeading;
        Hull = (int)Math.Floor(_rules.MaxHull * _rules.InitialHullFraction);
        Fuel = (int)Math.Floor(_rules.MaxFuel * _rules.InitialFuelFraction);
        Ammo = (int)Math.Floor(_rules.MaxAmmo * _rules.InitialAmmoFraction);
    }
}
