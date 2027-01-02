namespace SpaceBattle.Server;

// Номер игрока — индекс в неизменном составе снимка. Порядок записей важен.
internal readonly record struct JournalOrder(int Player, PlayerAction Action);

internal sealed record CommandJournal(int From, int Active, string? PreviousDigest,
    JournalOrder[][] Turns, JournalOrder[] Pending)
{
    internal const int Interval = 5;

    internal CommandJournal Record(int elapsed, string[] players, Intent[]? completed, Intent[] pending)
    {
        JournalOrder[] Encode(Intent[] orders) => Array.ConvertAll(orders,
            order => new JournalOrder(Array.IndexOf(players, order.Player), order.Action));
        var turns = completed == null ? Turns : [.. Turns, Encode(completed)];
        Guard.Data(From + turns.Length == elapsed, "Discontinuous command journal");
        return this with { Turns = turns, Pending = Encode(pending) };
    }

    // Новая пара снимков требует команд только с конца прежнего активного снимка.
    internal CommandJournal Rotate(string digest) =>
        new(Active, From + Turns.Length, digest, Turns[(Active - From)..], Pending);

    internal Checkpoint Replay(Checkpoint saved, bool rebuildActive = false)
    {
        var state = saved.State;
        Guard.Data(state.Elapsed == Active || state.Elapsed == From, "Journal and snapshot disagree");
        var players = state.Players;
        Intent[] Decode(JournalOrder[] orders) => Array.ConvertAll(orders,
            order => new Intent(players[order.Player].Player, order.Action));
        var end = rebuildActive ? Active : From + Turns.Length;
        if (state.Elapsed < end)
        {
            var match = BattleMatch.Restore(state, MeteorSequence.Create(state.Rules, saved.Seed, state.Elapsed));
            while (match.Elapsed < end)
                GameSession.Execute(match, Decode(Turns[match.Elapsed - From]), saved.Last);
            state = match.Capture();
        }
        return saved with { State = state, Pending = rebuildActive ? [] : Decode(Pending) };
    }
}
