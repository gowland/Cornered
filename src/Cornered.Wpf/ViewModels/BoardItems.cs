using Cornered.Engine;
using ReactiveUI;

namespace Cornered.Wpf.ViewModels;

public enum SeatController
{
    Human,
    Heuristic,
    Evolved,
}

/// <summary>Display data for one board square.</summary>
public sealed record SquareItem(int Index, double Left, double Top, double Size, string Fill, bool IsFlagSquare);

public enum PointKind
{
    Empty,
    Flag,
    Regular,
}

/// <summary>Display data for one intersection. Immutable so DynamicData only re-emits points that changed.</summary>
public sealed record PointItem(
    int Index,
    int X,
    int Y,
    double CenterX,
    double CenterY,
    PointKind Kind,
    string Color,
    int Value,
    bool IsLegal,
    bool IsSelected,
    bool IsLastMove,
    string Hint);

/// <summary>A strength button (1, 2 or 3) and whether it can be chosen for the selected intersection.</summary>
public sealed record ValueOption(int Value, bool IsAvailable, bool IsChosen)
{
    public string Name => StrengthDisplay.Name(Value);
}

public static class StrengthDisplay
{
    public static string Name(int value) => value switch
    {
        1 => "Rock",
        2 => "Paper",
        3 => "Scissors",
        _ => value.ToString(),
    };
}

public sealed class SeatViewModel(int player) : ReactiveObject
{
    private static readonly string[] Corners = ["NW", "NE", "SE", "SW"];

    private SeatController _controller;
    private int _reserve = GameState.TokensPerPlayer;
    private int _territory;
    private bool _isActive;
    private bool _isWinner;

    public int Player { get; } = player;

    public string Name { get; } = Rules.PlayerNames[player];

    public string Corner => Corners[Player];

    public string Color => Palette.Colors[Player];

    public IReadOnlyList<SeatController> Controllers { get; } = Enum.GetValues<SeatController>();

    public SeatController Controller
    {
        get => _controller;
        set => this.RaiseAndSetIfChanged(ref _controller, value);
    }

    public int Reserve
    {
        get => _reserve;
        set => this.RaiseAndSetIfChanged(ref _reserve, value);
    }

    public int Territory
    {
        get => _territory;
        set => this.RaiseAndSetIfChanged(ref _territory, value);
    }

    public bool IsActive
    {
        get => _isActive;
        set => this.RaiseAndSetIfChanged(ref _isActive, value);
    }

    public bool IsWinner
    {
        get => _isWinner;
        set => this.RaiseAndSetIfChanged(ref _isWinner, value);
    }
}

public static class Palette
{
    public static readonly IReadOnlyList<string> Colors = ["#EF4444", "#3B82F6", "#EAB308", "#22C55E"];

    public const string UnownedSquare = "#182334";

    /// <summary>Tints a player colour for an owned square (#AARRGGBB).</summary>
    public static string SquareTint(int player) => "#40" + Colors[player][1..];
}
