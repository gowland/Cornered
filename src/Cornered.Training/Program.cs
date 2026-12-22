using System.Diagnostics;
using Cornered.Engine;
using Cornered.Engine.Ai;

return args.FirstOrDefault() switch
{
    "tournament" => RunTournament(Options.Parse(args[1..])),
    "evolve" => RunEvolution(Options.Parse(args[1..])),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("""
        Cornered training tools

          tournament [--games 400] [--seed 1] [--max-turns 1000]
                     [--seats heuristic,random,heuristic,random] [--weights weights/evolved.json]
              Seat types: random, heuristic (default weights), evolved (weights from --weights).
              Seats rotate around the table each game; the starting player is random per game.

          evolve [--generations 20] [--population 16] [--games 16] [--seed 1] [--max-turns 1000]
                 [--output weights/evolved.json]
              Genetic search over heuristic weights. --games must be a multiple of 4.
        """);
    return 1;
}

static int RunTournament(Options o)
{
    var weightsPath = o.Get("weights", "weights/evolved.json");
    var seats = o.Get("seats", "heuristic,random,heuristic,random").Split(',', StringSplitOptions.TrimEntries);
    if (seats.Length != 4)
    {
        Console.Error.WriteLine("--seats needs exactly four comma-separated seat types.");
        return 1;
    }

    var lineup = new List<(string, Func<IAgent>)>();
    foreach (var seat in seats)
    {
        switch (seat)
        {
            case "random":
                lineup.Add((seat, () => new RandomAgent()));
                break;
            case "heuristic":
                lineup.Add((seat, () => new HeuristicAgent()));
                break;
            case "evolved":
                var weights = HeuristicWeights.Load(weightsPath);
                lineup.Add((seat, () => new HeuristicAgent(weights, "evolved")));
                break;
            default:
                Console.Error.WriteLine($"Unknown seat type '{seat}'.");
                return 1;
        }
    }

    var games = o.GetInt("games", 400);
    var stopwatch = Stopwatch.StartNew();
    var result = Tournament.Run(lineup, games, o.GetInt("seed", 1), o.GetInt("max-turns", 1000));
    Console.WriteLine($"{games} games, seats [{string.Join(", ", seats)}], {stopwatch.Elapsed.TotalSeconds:F1}s");
    Console.WriteLine();
    Console.WriteLine("| Agent | Seats played | Victory share per seat | ±95% | Wins (incl. shared) | Mean territory |");
    Console.WriteLine("|---|---:|---:|---:|---:|---:|");
    foreach (var s in result.Seats)
    {
        Console.WriteLine(
            $"| {s.Agent} | {s.Games} | {s.PointsPerGame:P1} | {1.96 * s.PointsStdError:P1} | {s.Wins} | {s.MeanTerritory:F1} |");
    }

    Console.WriteLine();
    Console.WriteLine("End reasons: " + string.Join(", ", result.EndReasons.OrderBy(r => r.Key).Select(r => $"{r.Key} {r.Value}")));
    return 0;
}

static int RunEvolution(Options o)
{
    var options = new EvolutionOptions
    {
        Generations = o.GetInt("generations", 20),
        PopulationSize = o.GetInt("population", 16),
        GamesPerCandidate = o.GetInt("games", 16),
        MaxTurns = o.GetInt("max-turns", 1000),
        Seed = o.GetInt("seed", 1),
    };
    var output = o.Get("output", "weights/evolved.json");
    var stopwatch = Stopwatch.StartNew();
    var progress = new SynchronousProgress<GenerationReport>(r =>
        Console.WriteLine(
            $"Generation {r.Generation,3}: best {r.BestFitness:P1}, mean {r.MeanFitness:P1}  ({stopwatch.Elapsed.TotalSeconds:F0}s)"));

    var result = Evolution.Run(options, progress);
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
    File.WriteAllText(output, result.Best.ToJson());
    Console.WriteLine($"Champion validation fitness {result.Fitness:P1}. Saved to {output}:");
    Console.WriteLine(result.Best.ToJson());
    return 0;
}

internal sealed class Options(Dictionary<string, string> values)
{
    public static Options Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new ArgumentException($"Expected '--name value' but found '{args[i]}'.");
            }

            values[args[i][2..]] = args[++i];
        }

        return new Options(values);
    }

    public string Get(string name, string fallback) => values.GetValueOrDefault(name, fallback);

    public int GetInt(string name, int fallback) => values.TryGetValue(name, out var v) ? int.Parse(v) : fallback;
}

internal sealed class SynchronousProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
