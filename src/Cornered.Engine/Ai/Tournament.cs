namespace Cornered.Engine.Ai;

public static class GameRunner
{
    /// <summary>
    /// Plays one game with agents seated by player index. The turn cap is a simulation safety limit,
    /// adjudicated by territory; it is not part of the game rules.
    /// </summary>
    public static GameState Play(IReadOnlyList<IAgent> agents, int seed, int maxTurns = 1000)
    {
        if (agents.Count != GameState.PlayerCount)
        {
            throw new ArgumentException("Exactly four agents are required.", nameof(agents));
        }

        var random = new Random(seed);
        var state = Rules.NewGame(random);
        while (!state.IsOver && state.Turn <= maxTurns)
        {
            var moves = Rules.LegalMoves(state);
            if (moves.Count == 0)
            {
                state = Rules.Pass(state);
                continue;
            }

            var move = agents[state.CurrentPlayer].ChooseMove(state, moves, random);
            if (!moves.Contains(move))
            {
                throw new InvalidOperationException($"{agents[state.CurrentPlayer].Name} chose illegal move {move}.");
            }

            state = Rules.ApplyLegalMove(state, move).State;
        }

        return Rules.AdjudicateTurnCap(state);
    }
}

public sealed record SeatResult(string Agent, int Games, double Points, int Wins, double MeanTerritory, double PointsStdError)
{
    /// <summary>Mean share of each game's victory (shared wins are split equally).</summary>
    public double PointsPerGame => Points / Games;
}

public sealed record TournamentResult(IReadOnlyList<SeatResult> Seats, IReadOnlyDictionary<EndReason, int> EndReasons, int Games);

public static class Tournament
{
    /// <summary>
    /// Plays games with the four lineup entries rotated around the table each game, so every entry
    /// plays every colour equally often. The starting player is randomized from each game's seed.
    /// </summary>
    public static TournamentResult Run(
        IReadOnlyList<(string Name, Func<IAgent> Create)> lineup,
        int games,
        int seed,
        int maxTurns = 1000)
    {
        if (lineup.Count != GameState.PlayerCount)
        {
            throw new ArgumentException("Exactly four seats are required.", nameof(lineup));
        }

        var perGame = new (string Name, double Points, int Territory)[games][];
        var reasons = new EndReason[games];
        Parallel.For(0, games, game =>
        {
            var agents = new IAgent[GameState.PlayerCount];
            var names = new string[GameState.PlayerCount];
            for (var slot = 0; slot < GameState.PlayerCount; slot++)
            {
                var player = (slot + game) % GameState.PlayerCount;
                agents[player] = lineup[slot].Create();
                names[player] = lineup[slot].Name;
            }

            var final = GameRunner.Play(agents, seed + game, maxTurns);
            var scores = Rules.TerritoryScores(final);
            reasons[game] = final.EndReason;
            perGame[game] = Enumerable.Range(0, GameState.PlayerCount)
                .Select(p => (names[p], final.Winners.Contains(p) ? 1.0 / final.Winners.Count : 0.0, scores[p]))
                .ToArray();
        });

        var seats = perGame
            .SelectMany(g => g)
            .GroupBy(r => r.Name)
            .Select(g =>
            {
                var points = g.Select(r => r.Points).ToArray();
                var mean = points.Average();
                var variance = points.Length > 1 ? points.Sum(p => (p - mean) * (p - mean)) / (points.Length - 1) : 0;
                return new SeatResult(
                    g.Key,
                    points.Length,
                    points.Sum(),
                    points.Count(p => p > 0),
                    g.Average(r => r.Territory),
                    Math.Sqrt(variance / points.Length));
            })
            .OrderByDescending(s => s.PointsPerGame)
            .ToList();

        var endReasons = reasons.GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
        return new TournamentResult(seats, endReasons, games);
    }
}
