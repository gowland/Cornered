# Cornered

A four-player territory game with elements of Chinese Checkers, Rock Paper Scissors and the Game of Life, for
Windows. Built with WPF, [ReactiveUI](https://www.reactiveui.net/) and [DynamicData](https://github.com/reactivemarbles/DynamicData),
plus trainable bot players.

![Cornered board showing rock, paper and scissors tokens](docs/screenshot.png)

## Rules in brief

The authoritative rules are in [`openspec/specs/game-rules/spec.md`](openspec/specs/game-rules/spec.md).

- An 8×8 board of squares; tokens go on the 81 intersections. Each player has a strength-0 flag fixed at their
  corner and 10 regular tokens.
- Place on an empty intersection that touches a square you own, choosing Rock (1), Paper (2), or Scissors (3).
  You may not choose a value already on any square touching that intersection, including your own tokens.
- A square with one colour belongs to that colour. With two colours, Scissors beats Paper, Paper beats Rock, and
  Rock beats Scissors. Any regular token beats a flag.
- Placing a third regular token on a square returns the existing token that beats the new one to its owner.
- Own an opponent's flag square to win. If every token is placed, or all four players must pass in a row, the most
  squares wins; tied leaders share the win.

## Projects

| Project | Purpose |
|---|---|
| `src/Cornered.Engine` | UI-independent rules engine (immutable `GameState`, `Rules`), plus bots, tournaments and the genetic algorithm in `Ai/`. |
| `src/Cornered.Wpf` | Hot-seat desktop game. Any colour can be played by a human, the hand-written heuristic bot, or the evolved bot. |
| `src/Cornered.Training` | Command-line tournaments and weight evolution. |
| `tests/Cornered.Tests` | xUnit tests for the rules (spec scenarios), bots, and the view model. |

## Build, test and play

Requires the .NET 10 SDK on Windows.

```powershell
dotnet test
dotnet run --project src/Cornered.Wpf
```

Click a glowing intersection, pick a Rock, Paper, or Scissors icon, then **Place token**. Hover an icon for its name
or an intersection to see why it is or isn't playable. Use the drop-down beside each colour to hand it to a bot.

## How the UI uses ReactiveUI and DynamicData

`GameViewModel` keeps one immutable `GameState` as the source of truth:

- Every position, selection or seat change is projected into DynamicData `SourceCache`s of board squares,
  intersections, seats and strength options. Items are immutable records and only changed records are updated, so
  only those board items re-render. The view binds to them with `SortAndBind`.
- User actions are `ReactiveCommand`s whose `canExecute` observables follow the rules. For example, **Pass** is only
  enabled when the human to move has no legal placement.
- Bot seats are an observable pipeline: when it is a bot's turn, a timer on an injected `IScheduler` fires its move.
  `Switch` cancels a pending move if the position or seat controllers change. Tests drive this with `TestScheduler`.
- The window is a `ReactiveWindow<GameViewModel>` using `OneWayBind` and `BindCommand`.

## Bots and training

See [`docs/experiments.md`](docs/experiments.md) for the method and full results. In short, a genetic algorithm tuned
the heuristic bot's seven feature weights. The evolved bot wins **43.7% ± 2.2%** of games against three copies of the
hand-written bot, where 25% would be parity.

```powershell
# Evolve weights (about 3–4 minutes)
dotnet run --project src/Cornered.Training -c Release -- evolve --generations 30 --population 24 --games 32 --seed 1 --output weights/evolved.json

# Evaluate
dotnet run --project src/Cornered.Training -c Release -- tournament --games 2000 --seed 300000 --seats evolved,heuristic,heuristic,heuristic
```

The WPF app loads `weights/evolved.json` for its **Evolved** seats.
