using System.Text.Json;
using SpaceBattle.Client;

int duration = 0;
if (args.Length is < 2 or > 3
    || (args.Length == 3 && (!int.TryParse(args[2], out duration) || duration < 2))
    || !int.TryParse(args[1], out var count) || count < 4 || (count != 4 && count % 10 != 0))
{
    Console.Error.WriteLine("Verify HOST:5080 CLIENTS [SECONDS] (4 для 2×2; кратно 10 для 5×5)");
    return 1;
}
try
{
    var report = await NetworkMatch.Run(AgentConnection.Endpoint(args[0]), count, duration == 0 ? null : duration);
    Console.WriteLine(JsonSerializer.Serialize(report));
    return report.Pass ? 0 : 2;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
