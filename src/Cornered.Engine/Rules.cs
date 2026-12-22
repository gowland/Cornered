namespace Cornered.Engine;

public sealed class IllegalActionException(string message) : InvalidOperationException(message);

/// <summary>Outcome of a placement: the resolved position and any tokens returned to reserves.</summary>
public sealed record MoveResult(GameState State, IReadOnlyList<Token> Captured);

/// <summary>The game rules from openspec/specs/game-rules/spec.md.</summary>
public static class Rules
{
    public static readonly IReadOnlyList<string> PlayerNames = ["Red", "Blue", "Gold", "Green"];

    /// <summary>Flag intersections, in clockwise seat order: NW, NE, SE, SW.</summary>
    public static readonly IReadOnlyList<(int X, int Y)> FlagPoints = [(0, 0), (8, 0), (8, 8), (0, 8)];

    /// <summary>The square touching each player's flag.</summary>
    public static readonly IReadOnlyList<(int X, int Y)> FlagSquares = [(0, 0), (7, 0), (7, 7), (0, 7)];

    private static readonly int[] NoWinners = [];

    public static GameState NewGame(int startingPlayer)
    {
        if (startingPlayer is < 0 or >= GameState.PlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(startingPlayer));
        }

        var cells = new Token?[GameState.PointsPerSide * GameState.PointsPerSide];
        for (var player = 0; player < GameState.PlayerCount; player++)
        {
            var (x, y) = FlagPoints[player];
            cells[GameState.Index(x, y)] = Token.Flag(player);
        }

        var reserves = Enumerable.Repeat(GameState.TokensPerPlayer, GameState.PlayerCount).ToArray();
        return new GameState(cells, reserves, startingPlayer, 0, 1, EndReason.None, NoWinners);
    }

    public static GameState NewGame(Random random) => NewGame(random.Next(GameState.PlayerCount));

    /// <summary>3 beats 2, 2 beats 1, 1 beats 3, and every regular value beats a flag (0).</summary>
    public static bool Beats(int a, int b) =>
        a != 0 && (b == 0 || (a == 3 && b == 2) || (a == 2 && b == 1) || (a == 1 && b == 3));

    public static IEnumerable<(int X, int Y)> SquareCorners(int x, int y)
    {
        yield return (x, y);
        yield return (x + 1, y);
        yield return (x, y + 1);
        yield return (x + 1, y + 1);
    }

    public static IEnumerable<(int X, int Y)> BorderingSquares(int x, int y)
    {
        for (var sx = x - 1; sx <= x; sx++)
        {
            for (var sy = y - 1; sy <= y; sy++)
            {
                if (sx is >= 0 and < GameState.SquaresPerSide && sy is >= 0 and < GameState.SquaresPerSide)
                {
                    yield return (sx, sy);
                }
            }
        }
    }

    /// <summary>Owner of square (x, y), or null when it is unowned.</summary>
    public static int? OwnerOfSquare(GameState state, int x, int y)
    {
        Token? flag = null;
        Token? first = null;
        Token? second = null;
        var regularCount = 0;
        foreach (var (cx, cy) in SquareCorners(x, y))
        {
            if (state.TokenAt(cx, cy) is not { } token)
            {
                continue;
            }

            if (token.IsFlag)
            {
                flag = token;
            }
            else if (regularCount++ == 0)
            {
                first = token;
            }
            else
            {
                second ??= token;
            }
        }

        if (first is not { } a)
        {
            return flag?.Player;
        }

        if (second is not { } b || a.Player == b.Player)
        {
            return a.Player;
        }

        // Legal play never leaves more than two regular tokens, with different values, on a square.
        return Beats(a.Value, b.Value) ? a.Player : b.Player;
    }

    public static int[] TerritoryScores(GameState state)
    {
        var scores = new int[GameState.PlayerCount];
        for (var y = 0; y < GameState.SquaresPerSide; y++)
        {
            for (var x = 0; x < GameState.SquaresPerSide; x++)
            {
                if (OwnerOfSquare(state, x, y) is { } owner)
                {
                    scores[owner]++;
                }
            }
        }

        return scores;
    }

    /// <summary>Strengths the player may place on (x, y); empty when the intersection is not playable.</summary>
    public static IReadOnlyList<int> LegalValuesAt(GameState state, int x, int y, int player)
    {
        if (state.IsOver || state.Reserve(player) <= 0 || state.TokenAt(x, y) is not null)
        {
            return [];
        }

        var hasAccess = false;
        Span<bool> forbidden = stackalloc bool[4];
        foreach (var (sx, sy) in BorderingSquares(x, y))
        {
            hasAccess |= OwnerOfSquare(state, sx, sy) == player;
            foreach (var (cx, cy) in SquareCorners(sx, sy))
            {
                if (state.TokenAt(cx, cy) is { IsFlag: false } token)
                {
                    forbidden[token.Value] = true;
                }
            }
        }

        if (!hasAccess)
        {
            return [];
        }

        var values = new List<int>(3);
        for (var value = 1; value <= 3; value++)
        {
            if (!forbidden[value])
            {
                values.Add(value);
            }
        }

        return values;
    }

    public static List<Move> LegalMoves(GameState state) => LegalMoves(state, state.CurrentPlayer);

    public static List<Move> LegalMoves(GameState state, int player)
    {
        var moves = new List<Move>();
        if (state.IsOver || state.Reserve(player) <= 0)
        {
            return moves;
        }

        for (var y = 0; y < GameState.PointsPerSide; y++)
        {
            for (var x = 0; x < GameState.PointsPerSide; x++)
            {
                foreach (var value in LegalValuesAt(state, x, y, player))
                {
                    moves.Add(new Move(x, y, value));
                }
            }
        }

        return moves;
    }

    public static bool IsLegal(GameState state, Move move) =>
        move.X is >= 0 and < GameState.PointsPerSide &&
        move.Y is >= 0 and < GameState.PointsPerSide &&
        LegalValuesAt(state, move.X, move.Y, state.CurrentPlayer).Contains(move.Value);

    /// <summary>Validates and applies a placement for the current player.</summary>
    public static MoveResult Play(GameState state, Move move)
    {
        if (state.IsOver)
        {
            throw new IllegalActionException("The game is over.");
        }

        if (!IsLegal(state, move))
        {
            throw new IllegalActionException($"{PlayerNames[state.CurrentPlayer]} cannot place {move}.");
        }

        return ApplyLegalMove(state, move);
    }

    /// <summary>
    /// Applies a move already known to be legal (for example, one taken from <see cref="LegalMoves(GameState)"/>).
    /// Skips validation so simulations stay fast.
    /// </summary>
    public static MoveResult ApplyLegalMove(GameState state, Move move)
    {
        var player = state.CurrentPlayer;

        // Captures are identified from one snapshot (pre-existing tokens plus the new one), then removed together.
        var capturePoints = new HashSet<(int X, int Y)>();
        foreach (var (sx, sy) in BorderingSquares(move.X, move.Y))
        {
            var regulars = SquareCorners(sx, sy)
                .Where(p => state.TokenAt(p.X, p.Y) is { IsFlag: false })
                .ToList();
            if (regulars.Count != 2)
            {
                continue;
            }

            foreach (var point in regulars)
            {
                if (Beats(state.TokenAt(point.X, point.Y)!.Value.Value, move.Value))
                {
                    capturePoints.Add(point);
                }
            }
        }

        var cells = state.CopyCells();
        var reserves = state.CopyReserves();
        cells[GameState.Index(move.X, move.Y)] = new Token(player, move.Value);
        reserves[player]--;
        var captured = new List<Token>(capturePoints.Count);
        foreach (var (x, y) in capturePoints)
        {
            var token = cells[GameState.Index(x, y)]!.Value;
            cells[GameState.Index(x, y)] = null;
            reserves[token.Player]++;
            captured.Add(token);
        }

        var resolved = new GameState(cells, reserves, player, 0, state.Turn + 1, EndReason.None, NoWinners);
        var flagWinners = FlagWinners(resolved, player);
        if (flagWinners.Count > 0)
        {
            return new MoveResult(Finish(resolved, EndReason.FlagControl, flagWinners), captured);
        }

        if (reserves.All(r => r == 0))
        {
            return new MoveResult(FinishByTerritory(resolved, EndReason.AllTokensDeployed), captured);
        }

        return new MoveResult(
            new GameState(cells, reserves, NextPlayer(player), 0, state.Turn + 1, EndReason.None, NoWinners),
            captured);
    }

    /// <summary>Forced pass. Illegal when the current player has a legal placement.</summary>
    public static GameState Pass(GameState state)
    {
        if (state.IsOver)
        {
            throw new IllegalActionException("The game is over.");
        }

        if (LegalMoves(state).Count > 0)
        {
            throw new IllegalActionException($"{PlayerNames[state.CurrentPlayer]} has a legal placement and must play.");
        }

        var passes = state.ConsecutivePasses + 1;
        var next = new GameState(
            state.CopyCells(),
            state.CopyReserves(),
            passes == GameState.PlayerCount ? state.CurrentPlayer : NextPlayer(state.CurrentPlayer),
            passes,
            state.Turn + 1,
            EndReason.None,
            NoWinners);
        return passes == GameState.PlayerCount ? FinishByTerritory(next, EndReason.FourConsecutivePasses) : next;
    }

    /// <summary>Ends a simulation at a safety limit using territory scoring. Not an in-game rule.</summary>
    public static GameState AdjudicateTurnCap(GameState state) =>
        state.IsOver ? state : FinishByTerritory(state, EndReason.SimulationTurnCap);

    /// <summary>Players qualifying for flag-control victory; the active player wins alone if they qualify.</summary>
    public static IReadOnlyList<int> FlagWinners(GameState state, int activePlayer)
    {
        var qualifiers = new List<int>();
        for (var player = 0; player < GameState.PlayerCount; player++)
        {
            for (var opponent = 0; opponent < GameState.PlayerCount; opponent++)
            {
                var (fx, fy) = FlagSquares[opponent];
                if (opponent != player && OwnerOfSquare(state, fx, fy) == player)
                {
                    qualifiers.Add(player);
                    break;
                }
            }
        }

        return qualifiers.Contains(activePlayer) ? [activePlayer] : qualifiers;
    }

    public static int NextPlayer(int player) => (player + 1) % GameState.PlayerCount;

    private static GameState FinishByTerritory(GameState state, EndReason reason)
    {
        var scores = TerritoryScores(state);
        var best = scores.Max();
        var winners = Enumerable.Range(0, GameState.PlayerCount).Where(p => scores[p] == best).ToArray();
        return Finish(state, reason, winners);
    }

    private static GameState Finish(GameState state, EndReason reason, IReadOnlyList<int> winners) =>
        new(state.CopyCells(), state.CopyReserves(), state.CurrentPlayer, state.ConsecutivePasses, state.Turn, reason, winners);
}
