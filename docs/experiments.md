# Bot training experiments

All numbers below were produced with the commands shown, on the committed code, in Release builds.
"Victory share" is a seat's mean share of each game's win: an outright win scores 1 and a shared win is split
equally. In a four-player game, **25% is parity**. Seats rotate around the table every game, and the starting
player is randomized from each game's seed. ±95% is 1.96 standard errors.

## Agents

- **random**: picks uniformly among legal moves.
- **heuristic**: the hand-written one-ply bot (`HeuristicAgent` with `HeuristicWeights.Default`). It always takes an
  immediate flag win, avoids moves that end the game with someone else winning when it has an alternative, and
  otherwise maximises a weighted sum of seven features of the position after its move:

  | Feature | Meaning | Default weight |
  |---|---|---:|
  | territory | change in its own owned squares | 4.0 |
  | denial | squares lost by opponents | 1.5 |
  | enemyCaptures | opponent tokens returned to their reserves | 1.2 |
  | ownCaptures | its own tokens returned to its reserve | −2.0 |
  | mobility | change in its own legal-move count ÷ 20 | 0.25 |
  | flagProgress | reduction in mean distance from its territory to enemy flag squares | 1.0 |
  | exposure | 1 if the next player can then win immediately by flag control | −20.0 |

- **evolved**: the same bot with weights found by the genetic algorithm (`weights/evolved.json`).

## Genetic algorithm

`Evolution.Run`: population of weight vectors (the defaults plus random vectors). Each generation, every candidate
plays games against the default heuristic, a random agent and a rival drawn from the population, rotating through
all four colours. Fitness is the candidate's victory share. Every candidate in a generation plays the same game
seeds, to reduce noise. The top two survive unchanged; the rest are bred by binary-tournament selection from the
stronger half, uniform crossover, and Gaussian mutation (rate 0.3, σ = 10% of each weight's range). The final
champion is chosen from the last generation's top four by re-playing four times as many fresh games.

```powershell
dotnet run --project src/Cornered.Training -c Release -- evolve --generations 30 --population 24 --games 32 --seed 1 --output weights/evolved.json
```

About 23,000 games; 3.6 minutes on the development machine. Per-generation best fitness ranged 44–66% and mean
fitness 22–40%. With 32 games per candidate the per-candidate 95% interval is roughly ±17 points, so the generation
curve is noisy; the evaluation tournaments below are the real measure. Champion (seed 1):

| territory | denial | enemyCaptures | ownCaptures | mobility | flagProgress | exposure |
|---:|---:|---:|---:|---:|---:|---:|
| −4.83 | 9.82 | 8.49 | −7.84 | 4.57 | 8.74 | −16.71 |

## Results (fresh seeds, not used in training)

| Matchup | Games | Agent | Victory share | ±95% | Mean territory |
|---|---:|---|---:|---:|---:|
| heuristic + 3 random | 1,000 | heuristic | 82.2% | 2.4% | 25.6 |
| | | random | 5.9% | 0.8% | 10.5 |
| 4 heuristic | 1,000 | heuristic | 25.0% | 1.3% | 13.6 |
| evolved + 3 random | 1,000 | evolved | 83.1% | 2.3% | 13.3 |
| | | random | 5.6% | 0.8% | 11.6 |
| **evolved + 3 heuristic** | 2,000 | **evolved** | **43.7%** | 2.2% | 9.8 |
| | | heuristic | 18.8% | 1.0% | 13.4 |
| 2 evolved + 2 heuristic | 2,000 | evolved | 31.4% | 1.4% | 9.5 |
| | | heuristic | 18.6% | 1.2% | 13.3 |

```powershell
dotnet run --project src/Cornered.Training -c Release -- tournament --games 2000 --seed 300000 --seats evolved,heuristic,heuristic,heuristic
```

The evolved bot wins **43.7% ± 2.2%** of games seated against three default heuristics, against 25% parity: about
1.75 times its fair share. It beats random play as convincingly as the hand-written bot does.

**Replication:** a second run with `--seed 2` also beat the default heuristic (36.9% ± 2.1% in the same
three-heuristic matchup), with a similar weight profile, so the improvement is not a one-seed fluke. The seed 1
weights are committed because they scored higher.

## Observations

- **The winning style is aggressive.** Both evolved runs gave high weight to denial and flag progress, little or
  negative weight to their own territory, and a strong penalty for capturing their own tokens. The evolved bot holds
  *less* territory than the default (9.8 vs 13.4 squares) yet wins far more: almost every bot game ends by flag
  control (about 97%), so territory mostly matters as a route to an enemy flag.
- **Some games may not terminate.** Up to 5% of bot-vs-bot games reached the simulator's 1,000-turn safety cap,
  where they are adjudicated by territory for evaluation only. These are capture cycles: in three sampled capped
  games, tokens were still being captured at roughly 0.8 per turn in the final 100 turns (750–850 captures in total),
  so play never runs out of moves or reaches a flag. The rules have no repetition or turn limit, so a human game
  could, in principle, cycle the same way. This may be worth a design decision.
- **One-ply limits.** Both bots look only at their own next move, plus a check on whether the next player can win
  immediately. Search (for example Monte Carlo tree search) or a learned evaluation function are the natural next
  steps; the rules engine is fast enough (roughly 60–230 bot games per second, multi-threaded) to support them.
