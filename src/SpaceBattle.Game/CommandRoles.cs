namespace SpaceBattle.Game;

/// <summary>Роль объекта, который может выполнить поворот вправо.</summary>
public interface ITurnRight
{
    void TurnRight();
}

public interface ITurnLeft { void TurnLeft(); }
public interface IWeapon { void Fire(); }
public interface ISupplyRequester { void RequestSupply(); }
