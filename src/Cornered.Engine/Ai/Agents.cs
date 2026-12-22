using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cornered.Engine.Ai;

public interface IAgent
{
    string Name { get; }

    Move ChooseMove(GameState state, IReadOnlyList<Move> legalMoves, Random random);
}

public sealed class RandomAgent : IAgent
{
    public string Name => "random";

    public Move ChooseMove(GameState state, IReadOnlyList<Move> legalMoves, Random random) =>
        legalMoves[random.Next(legalMoves.Count)];
}

/// <summary>Weights for the heuristic features. Immediate wins and immediate losses are always handled first.</summary>
public sealed record HeuristicWeights(
    double Territory,
    double Denial,
    double EnemyCaptures,
    double OwnCaptures,
    double Mobility,
    double FlagProgress,
    double Exposure)
{
    public const int Count = 7;

    public static HeuristicWeights Default { get; } = new(
        Territory: 4.0,
        Denial: 1.5,
        EnemyCaptures: 1.2,
        OwnCaptures: -2.0,
        Mobility: 0.25,
        FlagProgress: 1.0,
        Exposure: -20.0);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public double[] ToArray() => [Territory, Denial, EnemyCaptures, OwnCaptures, Mobility, FlagProgress, Exposure];

    public static HeuristicWeights FromArray(IReadOnlyList<double> v) => new(v[0], v[1], v[2], v[3], v[4], v[5], v[6]);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static HeuristicWeights FromJson(string json) =>
        JsonSerializer.Deserialize<HeuristicWeights>(json, JsonOptions)
        ?? throw new InvalidDataException("Weights file is empty.");

    public static HeuristicWeights Load(string path) => FromJson(File.ReadAllText(path));
}

/// <summary>Feature values describing the consequences of one candidate move for the mover.</summary>
public readonly record struct MoveFeatures(
    double Territory,
    double Denial,
    double EnemyCaptures,
    double OwnCaptures,
    double Mobility,
    double FlagProgress,
    double Exposure,
    bool Wins,
    bool Loses)
{
    public double Score(HeuristicWeights w) =>
        (w.Territory * Territory) + (w.Denial * Denial) + (w.EnemyCaptures * EnemyCaptures) +
        (w.OwnCaptures * OwnCaptures) + (w.Mobility * Mobility) + (w.FlagProgress * FlagProgress) +
        (w.Exposure * Exposure);
}

/// <summary>One-ply greedy agent: scores every legal move with weighted features and picks the best.</summary>
public sealed class HeuristicAgent(HeuristicWeights weights, string name = "heuristic") : IAgent
{
    public HeuristicAgent()
        : this(HeuristicWeights.Default)
    {
    }

    public string Name { get; } = name;

    public HeuristicWeights Weights { get; } = weights;

    public Move ChooseMove(GameState state, IReadOnlyList<Move> legalMoves, Random random)
    {
        if (legalMoves.Count == 0)
        {
            throw new ArgumentException("No legal moves to choose from.", nameof(legalMoves));
        }

        var context = FeatureContext.For(state);
        var scored = legalMoves.Select(m => (Move: m, Features: Features.Evaluate(state, m, context))).ToList();

        // Always take an immediate win; avoid handing the game to someone else when there is an alternative.
        var winning = scored.Where(s => s.Features.Wins).ToList();
        if (winning.Count > 0)
        {
            scored = winning;
        }
        else if (scored.Any(s => !s.Features.Loses))
        {
            scored = scored.Where(s => !s.Features.Loses).ToList();
        }

        var best = double.NegativeInfinity;
        var bestMoves = new List<Move>();
        foreach (var (move, features) in scored)
        {
            var score = features.Score(Weights);
            if (score > best + 1e-9)
            {
                best = score;
                bestMoves.Clear();
                bestMoves.Add(move);
            }
            else if (Math.Abs(score - best) <= 1e-9)
            {
                bestMoves.Add(move);
            }
        }

        return bestMoves[random.Next(bestMoves.Count)];
    }
}

public sealed record FeatureContext(int[] Scores, int Mobility, double FlagDistance)
{
    public static FeatureContext For(GameState state) => new(
        Rules.TerritoryScores(state),
        Rules.LegalMoves(state).Count,
        Features.EnemyFlagDistance(state, state.CurrentPlayer));
}

public static class Features
{
    public static MoveFeatures Evaluate(GameState state, Move move, FeatureContext? context = null)
    {
        context ??= FeatureContext.For(state);
        var player = state.CurrentPlayer;
        var result = Rules.ApplyLegalMove(state, move);
        var after = result.State;
        var scores = Rules.TerritoryScores(after);

        var denial = 0;
        for (var opponent = 0; opponent < GameState.PlayerCount; opponent++)
        {
            if (opponent != player)
            {
                denial += context.Scores[opponent] - scores[opponent];
            }
        }

        var wins = after.Winners.Contains(player);
        return new MoveFeatures(
            Territory: scores[player] - context.Scores[player],
            Denial: denial,
            EnemyCaptures: result.Captured.Count(t => t.Player != player),
            OwnCaptures: result.Captured.Count(t => t.Player == player),
            Mobility: (Rules.LegalMoves(after, player).Count - context.Mobility) / 20.0,
            FlagProgress: context.FlagDistance - EnemyFlagDistance(after, player),
            Exposure: !after.IsOver && NextPlayerCanWinImmediately(after) ? 1 : 0,
            Wins: wins,
            Loses: after.IsOver && !wins);
    }

    /// <summary>Mean Manhattan distance from the player's nearest owned square to each enemy flag square.</summary>
    public static double EnemyFlagDistance(GameState state, int player)
    {
        var owned = new List<(int X, int Y)>();
        for (var y = 0; y < GameState.SquaresPerSide; y++)
        {
            for (var x = 0; x < GameState.SquaresPerSide; x++)
            {
                if (Rules.OwnerOfSquare(state, x, y) == player)
                {
                    owned.Add((x, y));
                }
            }
        }

        if (owned.Count == 0)
        {
            return 2 * GameState.SquaresPerSide;
        }

        var total = 0.0;
        for (var opponent = 0; opponent < GameState.PlayerCount; opponent++)
        {
            if (opponent == player)
            {
                continue;
            }

            var (fx, fy) = Rules.FlagSquares[opponent];
            total += owned.Min(s => Math.Abs(s.X - fx) + Math.Abs(s.Y - fy));
        }

        return total / (GameState.PlayerCount - 1);
    }

    /// <summary>
    /// Whether the player to move can immediately win by flag control. Only intersections within two of a board
    /// edge on both axes can change a flag square's owner (directly, or by capturing a token on one of its
    /// corners), so the rest are skipped.
    /// </summary>
    public static bool NextPlayerCanWinImmediately(GameState state)
    {
        var player = state.CurrentPlayer;
        foreach (var move in Rules.LegalMoves(state))
        {
            if (NearEdge(move.X) && NearEdge(move.Y) &&
                Rules.ApplyLegalMove(state, move).State.Winners.Contains(player))
            {
                return true;
            }
        }

        return false;

        static bool NearEdge(int c) => c <= 2 || c >= GameState.PointsPerSide - 3;
    }
}
