using SpaceBattle.Game.Generated;

namespace SpaceBattle.Game.Match;

/// <summary>Разрешает приказ в текущей области зависимостей матча.</summary>
internal sealed class MatchActionFactory(Ioc ioc)
{
    public ICommand Create(MatchShip ship, PlayerAction action) => ActionCommands.Create(ioc, ship, action);
}
