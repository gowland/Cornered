using Cornered.Engine;
using Cornered.Engine.Ai;

namespace Cornered.Tests;

public class AgentTests
{
    [Fact]
    public void Heuristic_takes_an_immediate_flag_win()
    {
        var state = Rules.NewGame(0).WithToken(6, 0, new Token(0, 1));
        var moves = Rules.LegalMoves(state);

        var move = new HeuristicAgent().ChooseMove(state, moves, new Random(1));

        Assert.Equal([0], Rules.Play(state, move).State.Winners);
    }

    [Fact]
    public void Exposure_flags_moves_that_let_the_next_player_win_immediately()
    {
        var quiet = Rules.NewGame(0);
        Assert.All(Rules.LegalMoves(quiet), move => Assert.Equal(0, Features.Evaluate(quiet, move).Exposure));

        // A blue 1 at (6,7) gives Blue access to Gold's flag square, so Blue (next after Red) can take it.
        var threatened = Rules.NewGame(0).WithToken(6, 7, new Token(1, 1));
        Assert.True(Features.NextPlayerCanWinImmediately(threatened.WithCurrentPlayer(1)));
        Assert.Equal(1, Features.Evaluate(threatened, Rules.LegalMoves(threatened)[0]).Exposure);
    }

    [Fact]
    public void Evolution_is_deterministic_for_a_seed_and_produces_weights()
    {
        var options = new EvolutionOptions { Generations = 2, PopulationSize = 4, GamesPerCandidate = 4, Seed = 7 };

        var first = Evolution.Run(options);
        var second = Evolution.Run(options);

        Assert.Equal(first.Best, second.Best);
        Assert.Equal(2, first.History.Count);
        Assert.InRange(first.Fitness, 0, 1);
    }
}
