namespace Cornered.Engine;

/// <summary>A token on the board. Flags have strength 0; regular tokens have 1, 2 or 3.</summary>
public readonly record struct Token(int Player, int Value)
{
    public bool IsFlag => Value == 0;

    public static Token Flag(int player) => new(player, 0);
}

/// <summary>Placement of a regular token with the chosen strength on intersection (X, Y).</summary>
public readonly record struct Move(int X, int Y, int Value)
{
    public override string ToString() => $"{Value} at ({X}, {Y})";
}

public enum EndReason
{
    None,
    FlagControl,
    AllTokensDeployed,
    FourConsecutivePasses,

    /// <summary>Simulation safety limit used by training tools only; not a game rule.</summary>
    SimulationTurnCap,
}

/// <summary>Immutable game position. Use <see cref="Rules"/> to create successor positions.</summary>
public sealed class GameState
{
    public const int SquaresPerSide = 8;
    public const int PointsPerSide = SquaresPerSide + 1;
    public const int PlayerCount = 4;
    public const int TokensPerPlayer = 10;

    private readonly Token?[] _cells;
    private readonly int[] _reserves;

    internal GameState(
        Token?[] cells,
        int[] reserves,
        int currentPlayer,
        int consecutivePasses,
        int turn,
        EndReason endReason,
        IReadOnlyList<int> winners)
    {
        _cells = cells;
        _reserves = reserves;
        CurrentPlayer = currentPlayer;
        ConsecutivePasses = consecutivePasses;
        Turn = turn;
        EndReason = endReason;
        Winners = winners;
    }

    public int CurrentPlayer { get; }

    public int ConsecutivePasses { get; }

    /// <summary>1-based count of turns, including passes.</summary>
    public int Turn { get; }

    public EndReason EndReason { get; }

    public IReadOnlyList<int> Winners { get; }

    public bool IsOver => EndReason != EndReason.None;

    public Token? TokenAt(int x, int y) => _cells[Index(x, y)];

    public int Reserve(int player) => _reserves[player];

    /// <summary>Returns a copy with an intersection replaced. Intended for setting up test or analysis positions.</summary>
    public GameState WithToken(int x, int y, Token? token)
    {
        var cells = (Token?[])_cells.Clone();
        cells[Index(x, y)] = token;
        return new GameState(cells, (int[])_reserves.Clone(), CurrentPlayer, ConsecutivePasses, Turn, EndReason, Winners);
    }

    /// <summary>Returns a copy with one player's reserve replaced. Intended for setting up test or analysis positions.</summary>
    public GameState WithReserve(int player, int count)
    {
        var reserves = (int[])_reserves.Clone();
        reserves[player] = count;
        return new GameState((Token?[])_cells.Clone(), reserves, CurrentPlayer, ConsecutivePasses, Turn, EndReason, Winners);
    }

    /// <summary>Returns a copy with a different player to act. Intended for setting up test or analysis positions.</summary>
    public GameState WithCurrentPlayer(int player) =>
        new((Token?[])_cells.Clone(), (int[])_reserves.Clone(), player, ConsecutivePasses, Turn, EndReason, Winners);

    internal Token?[] CopyCells() => (Token?[])_cells.Clone();

    internal int[] CopyReserves() => (int[])_reserves.Clone();

    internal static int Index(int x, int y) => (y * PointsPerSide) + x;
}
