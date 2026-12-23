using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Cornered.Engine;
using Cornered.Engine.Ai;
using DynamicData;
using DynamicData.Binding;
using ReactiveUI;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Cornered.Wpf.ViewModels;

/// <summary>
/// Hot-seat game screen. The immutable <see cref="GameState"/> is the single source of truth; every change is
/// projected into DynamicData caches of board squares, intersections and seats, which the view binds to.
/// </summary>
public sealed class GameViewModel : ReactiveObject, IDisposable
{
    public const double Origin = 40;
    public const double Step = 65;
    public const double BoardPixels = (2 * Origin) + (GameState.SquaresPerSide * Step);

    private readonly IScheduler _scheduler;
    private readonly TimeSpan _aiDelay;
    private readonly Random _random;
    private readonly HeuristicWeights _evolvedWeights;
    private readonly CompositeDisposable _disposables = new();

    private readonly SourceCache<SquareItem, int> _squareCache = new(s => s.Index);
    private readonly SourceCache<PointItem, int> _pointCache = new(p => p.Index);
    private readonly SourceCache<SeatViewModel, int> _seatCache = new(s => s.Player);
    private readonly SourceCache<ValueOption, int> _valueCache = new(v => v.Value);
    private readonly SourceList<string> _log = new();

    private readonly ReadOnlyObservableCollection<SquareItem> _squares;
    private readonly ReadOnlyObservableCollection<PointItem> _points;
    private readonly ReadOnlyObservableCollection<SeatViewModel> _seats;
    private readonly ReadOnlyObservableCollection<ValueOption> _valueOptions;
    private readonly ReadOnlyObservableCollection<string> _logEntries;

    private readonly ObservableAsPropertyHelper<string> _title;
    private readonly ObservableAsPropertyHelper<string> _message;
    private readonly ObservableAsPropertyHelper<string?> _result;

    private GameState _state;
    private (int X, int Y)? _selectedPoint;
    private int? _selectedValue;
    private (int X, int Y)? _lastMove;

    public GameViewModel(IScheduler scheduler, HeuristicWeights? evolvedWeights = null, TimeSpan? aiDelay = null, int? seed = null)
    {
        _scheduler = scheduler;
        _aiDelay = aiDelay ?? TimeSpan.FromMilliseconds(450);
        _random = seed is { } s ? new Random(s) : new Random();
        _evolvedWeights = evolvedWeights ?? HeuristicWeights.Default;
        _state = Rules.NewGame(_random);

        _disposables.Add(_squareCache.Connect()
            .SortAndBind(out _squares, SortExpressionComparer<SquareItem>.Ascending(x => x.Index)).Subscribe());
        _disposables.Add(_pointCache.Connect()
            .SortAndBind(out _points, SortExpressionComparer<PointItem>.Ascending(x => x.Index)).Subscribe());
        _disposables.Add(_seatCache.Connect()
            .SortAndBind(out _seats, SortExpressionComparer<SeatViewModel>.Ascending(x => x.Player)).Subscribe());
        _disposables.Add(_valueCache.Connect()
            .SortAndBind(out _valueOptions, SortExpressionComparer<ValueOption>.Ascending(x => x.Value)).Subscribe());
        _disposables.Add(_log.Connect().Reverse().Bind(out _logEntries).Subscribe());

        _seatCache.AddOrUpdate(Enumerable.Range(0, GameState.PlayerCount).Select(p => new SeatViewModel(p)));

        // Any change of who controls a seat can turn the current turn into an AI (or human) turn.
        var controllersChanged = _seatCache.Connect()
            .WhenPropertyChanged(seat => seat.Controller, notifyOnInitialValue: false)
            .Select(_ => true)
            .StartWith(true);

        var turn = this.WhenAnyValue(x => x.State)
            .CombineLatest(controllersChanged, (state, _) => state);
        var humanTurn = turn.Select(state => !state.IsOver && !IsAiSeat(state.CurrentPlayer));
        var selection = this.WhenAnyValue(x => x.State)
            .CombineLatest(
                this.WhenAnyValue(x => x.SelectedPoint),
                this.WhenAnyValue(x => x.SelectedValue),
                controllersChanged,
                (state, point, value, _) => (State: state, Point: point, Value: value));

        SelectPointCommand = ReactiveCommand.Create<PointItem>(point => SelectPoint(point.X, point.Y), humanTurn);
        ChooseValueCommand = ReactiveCommand.Create<int>(value => SelectedValue = value, humanTurn);
        PlaceCommand = ReactiveCommand.Create(
            PlaceSelected,
            selection.Select(s => !s.State.IsOver && !IsAiSeat(s.State.CurrentPlayer) &&
                s.Point is { } p && s.Value is { } v && Rules.IsLegal(s.State, new Move(p.X, p.Y, v))));
        PassCommand = ReactiveCommand.Create(
            PassTurn,
            turn.Select(state => !state.IsOver && !IsAiSeat(state.CurrentPlayer) && Rules.LegalMoves(state).Count == 0));
        NewGameCommand = ReactiveCommand.Create(StartNewGame);

        _title = this.WhenAnyValue(x => x.State)
            .Select(state => state.IsOver ? "Game over" : $"{Rules.PlayerNames[state.CurrentPlayer]}'s move")
            .ToProperty(this, x => x.Title);
        _message = selection
            .Select(s => DescribeTurn(s.State, s.Point))
            .ToProperty(this, x => x.Message);
        _result = this.WhenAnyValue(x => x.State)
            .Select(DescribeResult)
            .ToProperty(this, x => x.Result);

        // Redraw the board whenever the position, selection or seat controllers change.
        _disposables.Add(selection.Subscribe(_ => Project()));

        // AI seats move after a short pause; a newer position (or a new game) cancels the pending move.
        _disposables.Add(Observable.Switch(turn.Select(state => !state.IsOver && IsAiSeat(state.CurrentPlayer)
                ? Observable.Timer(_aiDelay, scheduler).Select(_ => state)
                : Observable.Empty<GameState>()))
            .Where(state => ReferenceEquals(state, State))
            .Subscribe(PlayAiTurn));
        Log($"{Rules.PlayerNames[State.CurrentPlayer]} was randomly chosen to start.");
    }

    public static double BoardSize => BoardPixels;

    public ReadOnlyObservableCollection<SquareItem> Squares => _squares;

    public ReadOnlyObservableCollection<PointItem> Points => _points;

    public ReadOnlyObservableCollection<SeatViewModel> Seats => _seats;

    public ReadOnlyObservableCollection<ValueOption> ValueOptions => _valueOptions;

    public ReadOnlyObservableCollection<string> LogEntries => _logEntries;

    public ReactiveCommand<PointItem, RxVoid> SelectPointCommand { get; }

    public ReactiveCommand<int, RxVoid> ChooseValueCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> PlaceCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> PassCommand { get; }

    public ReactiveCommand<RxVoid, RxVoid> NewGameCommand { get; }

    public string Title => _title.Value;

    public string Message => _message.Value;

    public string? Result => _result.Value;

    public GameState State
    {
        get => _state;
        private set => this.RaiseAndSetIfChanged(ref _state, value);
    }

    public (int X, int Y)? SelectedPoint
    {
        get => _selectedPoint;
        private set => this.RaiseAndSetIfChanged(ref _selectedPoint, value);
    }

    public int? SelectedValue
    {
        get => _selectedValue;
        set => this.RaiseAndSetIfChanged(ref _selectedValue, value);
    }

    public SeatViewModel Seat(int player) => _seatCache.Lookup(player).Value;

    public void Dispose()
    {
        _disposables.Dispose();
        _squareCache.Dispose();
        _pointCache.Dispose();
        _seatCache.Dispose();
        _valueCache.Dispose();
        _log.Dispose();
    }

    private bool IsAiSeat(int player) => _seatCache.Lookup(player) is { HasValue: true } seat &&
        seat.Value.Controller != SeatController.Human;

    private void SelectPoint(int x, int y)
    {
        var values = Rules.LegalValuesAt(State, x, y, State.CurrentPlayer);
        if (values.Count == 0)
        {
            return;
        }

        SelectedPoint = (x, y);
        if (SelectedValue is not { } current || !values.Contains(current))
        {
            SelectedValue = values[0];
        }
    }

    private void PlaceSelected()
    {
        if (SelectedPoint is { } p && SelectedValue is { } v)
        {
            Apply(new Move(p.X, p.Y, v));
        }
    }

    private void PassTurn()
    {
        var player = State.CurrentPlayer;
        ClearSelection();
        State = Rules.Pass(State);
        Log($"{Rules.PlayerNames[player]} passed.");
        LogResult();
    }

    private void PlayAiTurn(GameState state)
    {
        var moves = Rules.LegalMoves(state);
        if (moves.Count == 0)
        {
            PassTurn();
            return;
        }

        var agent = Seat(state.CurrentPlayer).Controller == SeatController.Evolved
            ? new HeuristicAgent(_evolvedWeights, "evolved")
            : new HeuristicAgent();
        Apply(agent.ChooseMove(state, moves, _random));
    }

    private void Apply(Move move)
    {
        var player = State.CurrentPlayer;
        var result = Rules.Play(State, move);
        ClearSelection();
        _lastMove = (move.X, move.Y);
        State = result.State;

        var captured = result.Captured.Count == 0
            ? string.Empty
            : "; returned " + string.Join(", ", result.Captured.Select(t => $"{Rules.PlayerNames[t.Player]} {StrengthDisplay.Name(t.Value)}"));
        Log($"{Rules.PlayerNames[player]} placed {StrengthDisplay.Name(move.Value)} at ({move.X}, {move.Y}){captured}.");
        LogResult();
    }

    private void StartNewGame()
    {
        ClearSelection();
        _lastMove = null;
        _log.Clear();
        State = Rules.NewGame(_random);
        Log($"{Rules.PlayerNames[State.CurrentPlayer]} was randomly chosen to start.");
    }

    private void ClearSelection()
    {
        SelectedPoint = null;
        SelectedValue = null;
    }

    private void Log(string entry) => _log.Add(entry);

    private void LogResult()
    {
        if (DescribeResult(State) is { } result)
        {
            Log(result);
        }
    }

    private string DescribeTurn(GameState state, (int X, int Y)? selected)
    {
        if (state.IsOver)
        {
            return "The final territory is settled.";
        }

        var player = state.CurrentPlayer;
        if (IsAiSeat(player))
        {
            return $"{Rules.PlayerNames[player]} ({Seat(player).Controller} bot) is thinking…";
        }

        if (state.Reserve(player) == 0)
        {
            return "Your reserve is empty. Pass to continue.";
        }

        if (Rules.LegalMoves(state).Count == 0)
        {
            return "No legal placements. Pass; play may open up later.";
        }

        return selected is { } p
            ? $"Choose a strength for intersection ({p.X}, {p.Y}), then place."
            : $"{state.Reserve(player)} token(s) in reserve. Choose a glowing intersection.";
    }

    private static string? DescribeResult(GameState state)
    {
        if (!state.IsOver)
        {
            return null;
        }

        var names = string.Join(" & ", state.Winners.Select(w => Rules.PlayerNames[w]));
        var verb = state.Winners.Count == 1 ? "wins" : "share the win";
        var reason = state.EndReason switch
        {
            EndReason.FlagControl => "flag control",
            EndReason.AllTokensDeployed => "all tokens deployed, most territory",
            EndReason.FourConsecutivePasses => "four consecutive passes, most territory",
            _ => state.EndReason.ToString(),
        };
        return $"{names} {verb} — {reason}.";
    }

    /// <summary>Projects the current state into the DynamicData caches; unchanged records emit nothing.</summary>
    private void Project()
    {
        var state = State;
        var scores = Rules.TerritoryScores(state);
        var humanTurn = !state.IsOver && !IsAiSeat(state.CurrentPlayer);

        foreach (var seat in _seats)
        {
            seat.Reserve = state.Reserve(seat.Player);
            seat.Territory = scores[seat.Player];
            seat.IsActive = !state.IsOver && state.CurrentPlayer == seat.Player;
            seat.IsWinner = state.Winners.Contains(seat.Player);
        }

        var squares = new List<SquareItem>(GameState.SquaresPerSide * GameState.SquaresPerSide);
        for (var y = 0; y < GameState.SquaresPerSide; y++)
        {
            for (var x = 0; x < GameState.SquaresPerSide; x++)
            {
                var owner = Rules.OwnerOfSquare(state, x, y);
                squares.Add(new SquareItem(
                    (y * GameState.SquaresPerSide) + x,
                    Origin + (x * Step),
                    Origin + (y * Step),
                    Step,
                    owner is { } o ? Palette.SquareTint(o) : Palette.UnownedSquare,
                    Rules.FlagSquares.Contains((x, y))));
            }
        }

        UpdateChanged(_squareCache, squares);

        var points = new List<PointItem>(GameState.PointsPerSide * GameState.PointsPerSide);
        for (var y = 0; y < GameState.PointsPerSide; y++)
        {
            for (var x = 0; x < GameState.PointsPerSide; x++)
            {
                points.Add(BuildPoint(state, x, y, humanTurn));
            }
        }

        UpdateChanged(_pointCache, points);

        var available = SelectedPoint is { } sel && humanTurn
            ? Rules.LegalValuesAt(state, sel.X, sel.Y, state.CurrentPlayer)
            : [];
        UpdateChanged(
            _valueCache,
            new[] { 1, 2, 3 }.Select(v => new ValueOption(v, available.Contains(v), SelectedValue == v && available.Contains(v))));
    }

    /// <summary>Adds or updates only the records that differ, so bound views re-render just what changed.</summary>
    private static void UpdateChanged<T>(SourceCache<T, int> cache, IEnumerable<T> items)
        where T : notnull
    {
        cache.Edit(updater =>
        {
            foreach (var item in items)
            {
                var existing = updater.Lookup(cache.KeySelector(item));
                if (!existing.HasValue || !EqualityComparer<T>.Default.Equals(existing.Value, item))
                {
                    updater.AddOrUpdate(item);
                }
            }
        });
    }

    private PointItem BuildPoint(GameState state, int x, int y, bool humanTurn)
    {
        var index = (y * GameState.PointsPerSide) + x;
        var cx = Origin + (x * Step);
        var cy = Origin + (y * Step);
        var isLast = _lastMove == (x, y);
        if (state.TokenAt(x, y) is { } token)
        {
            return token.IsFlag
                ? new PointItem(index, x, y, cx, cy, PointKind.Flag, Palette.Colors[token.Player], 0, false, false, false,
                    $"{Rules.PlayerNames[token.Player]} flag (strength 0) at ({x}, {y})")
                : new PointItem(index, x, y, cx, cy, PointKind.Regular, Palette.Colors[token.Player], token.Value,
                    false, false, isLast, $"{Rules.PlayerNames[token.Player]} {StrengthDisplay.Name(token.Value)} at ({x}, {y})");
        }

        var legal = humanTurn ? Rules.LegalValuesAt(state, x, y, state.CurrentPlayer) : [];
        var hint = humanTurn ? ExplainEmptyPoint(state, x, y, legal) : $"({x}, {y})";
        return new PointItem(index, x, y, cx, cy, PointKind.Empty, "Transparent", 0, legal.Count > 0,
            SelectedPoint == (x, y), false, hint);
    }

    private static string ExplainEmptyPoint(GameState state, int x, int y, IReadOnlyList<int> legal)
    {
        var player = state.CurrentPlayer;
        if (legal.Count > 0)
        {
            return $"({x}, {y}): can place {string.Join(", ", legal.Select(StrengthDisplay.Name))}";
        }

        if (state.Reserve(player) == 0)
        {
            return $"({x}, {y}): reserve is empty";
        }

        var owns = Rules.BorderingSquares(x, y).Any(s => Rules.OwnerOfSquare(state, s.X, s.Y) == player);
        return owns
            ? $"({x}, {y}): Rock, Paper and Scissors are all already used on the surrounding squares (your own tokens count too)"
            : $"({x}, {y}): {Rules.PlayerNames[player]} owns none of the surrounding squares";
    }
}
