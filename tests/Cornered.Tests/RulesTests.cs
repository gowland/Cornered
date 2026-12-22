using Cornered.Engine;

namespace Cornered.Tests;

public class RulesTests
{
    private const int Red = 0, Blue = 1, Gold = 2, Green = 3;

    [Fact]
    public void New_game_has_four_flags_full_reserves_and_owned_flag_squares()
    {
        var state = Rules.NewGame(Red);

        for (var p = 0; p < 4; p++)
        {
            var (fx, fy) = Rules.FlagPoints[p];
            Assert.Equal(Token.Flag(p), state.TokenAt(fx, fy));
            Assert.Equal(10, state.Reserve(p));
            var (sx, sy) = Rules.FlagSquares[p];
            Assert.Equal(p, Rules.OwnerOfSquare(state, sx, sy));
        }

        Assert.Equal([1, 1, 1, 1], Rules.TerritoryScores(state));
    }

    [Fact]
    public void Opening_moves_are_the_three_free_corners_of_the_flag_square_with_any_value()
    {
        var moves = Rules.LegalMoves(Rules.NewGame(Gold)).ToHashSet();

        var expected = new[] { (7, 7), (8, 7), (7, 8) }
            .SelectMany(p => new[] { 1, 2, 3 }.Select(v => new Move(p.Item1, p.Item2, v)))
            .ToHashSet();
        Assert.Equal(expected, moves);
    }

    [Theory]
    [InlineData(3, 2, true)]
    [InlineData(2, 1, true)]
    [InlineData(1, 3, true)]
    [InlineData(2, 3, false)]
    [InlineData(1, 2, false)]
    [InlineData(3, 1, false)]
    [InlineData(1, 0, true)]
    [InlineData(0, 1, false)]
    public void Strength_is_cyclic_and_beats_flags(int a, int b, bool expected) =>
        Assert.Equal(expected, Rules.Beats(a, b));

    [Fact]
    public void Contested_square_goes_to_cyclic_winner_and_ignores_flag()
    {
        var state = Rules.NewGame(Red)
            .WithToken(1, 0, new Token(Blue, 3))
            .WithToken(0, 1, new Token(Gold, 1));

        // Red's flag square now holds a red flag, a blue 3 and a gold 1: 1 beats 3.
        Assert.Equal(Gold, Rules.OwnerOfSquare(state, 0, 0));
    }

    [Fact]
    public void Value_matching_any_regular_token_on_a_bordering_square_is_forbidden_even_own_colour()
    {
        var state = Rules.NewGame(Red).WithToken(1, 1, new Token(Red, 2));

        Assert.Equal([1, 3], Rules.LegalValuesAt(state, 1, 0, Red));
        Assert.Equal([1, 3], Rules.LegalValuesAt(state, 2, 2, Red));
    }

    [Fact]
    public void Placement_needs_an_owned_bordering_square_before_placement()
    {
        var state = Rules.NewGame(Red);

        Assert.Empty(Rules.LegalValuesAt(state, 4, 4, Red));
        Assert.Throws<IllegalActionException>(() => Rules.Play(state, new Move(4, 4, 1)));
    }

    [Fact]
    public void Rejected_move_leaves_the_position_unchanged()
    {
        var state = Rules.NewGame(Red);

        Assert.Throws<IllegalActionException>(() => Rules.Play(state, new Move(0, 0, 1)));

        Assert.Equal(Red, state.CurrentPlayer);
        Assert.Equal(10, state.Reserve(Red));
        Assert.Equal(Token.Flag(Red), state.TokenAt(0, 0));
    }

    [Fact]
    public void Third_regular_token_captures_the_existing_token_that_beats_it_even_the_movers_own()
    {
        // Square (0,0): red 1 at (1,0) and blue 2 at (0,1). Red places 3 at (1,1); red's own 1 beats 3.
        var state = Rules.NewGame(Red)
            .WithReserve(Red, 9).WithToken(1, 0, new Token(Red, 1))
            .WithReserve(Blue, 9).WithToken(0, 1, new Token(Blue, 2));

        var result = Rules.Play(state, new Move(1, 1, 3));

        Assert.Equal([new Token(Red, 1)], result.Captured);
        Assert.Null(result.State.TokenAt(1, 0));
        Assert.Equal(new Token(Blue, 2), result.State.TokenAt(0, 1));
        Assert.Equal(9, result.State.Reserve(Red));
    }

    [Fact]
    public void A_flag_does_not_count_towards_the_capture_trigger()
    {
        // Square (0,0): red flag + blue 1, so only one regular token before red places a 2 at (1,0).
        // Red's 3 at (2,0) gives red access through square (1,0).
        var state = Rules.NewGame(Red)
            .WithReserve(Blue, 9).WithToken(0, 1, new Token(Blue, 1))
            .WithReserve(Red, 9).WithToken(2, 0, new Token(Red, 3));

        var result = Rules.Play(state, new Move(1, 0, 2));

        Assert.Empty(result.Captured);
    }

    [Fact]
    public void Captures_use_one_snapshot_and_remove_a_shared_target_once()
    {
        // Point (4,4) borders squares (3,3) and (4,3). A blue 1 at (4,3) sits on both, each with one other token.
        var state = Rules.NewGame(Red)
            .WithToken(4, 3, new Token(Blue, 1))
            .WithToken(3, 3, new Token(Red, 2))
            .WithToken(5, 3, new Token(Red, 2))
            .WithReserve(Blue, 9)
            .WithReserve(Red, 8);

        var result = Rules.Play(state, new Move(4, 4, 3));

        Assert.Equal([new Token(Blue, 1)], result.Captured);
        Assert.Equal(10, result.State.Reserve(Blue));
        Assert.Null(result.State.TokenAt(4, 3));
    }

    [Fact]
    public void Active_player_wins_alone_by_owning_an_enemy_flag_square_and_the_flag_stays()
    {
        var state = Rules.NewGame(Red).WithToken(6, 0, new Token(Red, 1));

        var result = Rules.Play(state, new Move(7, 1, 2));

        Assert.Equal(EndReason.FlagControl, result.State.EndReason);
        Assert.Equal([Red], result.State.Winners);
        Assert.Equal(Token.Flag(Blue), result.State.TokenAt(8, 0));
    }

    [Fact]
    public void Non_active_players_who_gain_enemy_flag_squares_share_victory()
    {
        // Blue's flag square (7,0): green 1 beats gold 3, so green owns it. Gold's 2 owns Green's flag square (0,7).
        var state = Rules.NewGame(Red)
            .WithToken(7, 1, new Token(Gold, 3))
            .WithToken(8, 1, new Token(Green, 1))
            .WithToken(0, 7, new Token(Gold, 2));

        Assert.Equal([Gold, Green], Rules.FlagWinners(state, Red));
        Assert.Equal([Gold], Rules.FlagWinners(state, Gold));
    }

    [Fact]
    public void Cannot_pass_with_a_legal_move()
    {
        Assert.Throws<IllegalActionException>(() => Rules.Pass(Rules.NewGame(Red)));
    }

    [Fact]
    public void Four_consecutive_forced_passes_end_by_territory()
    {
        var state = Rules.NewGame(Red);
        for (var p = 0; p < 4; p++)
        {
            state = state.WithReserve(p, 0);
        }

        state = state.WithToken(3, 3, new Token(Green, 1)); // Green: flag square + 4 squares.
        for (var i = 0; i < 4; i++)
        {
            Assert.False(state.IsOver);
            state = Rules.Pass(state);
        }

        Assert.Equal(EndReason.FourConsecutivePasses, state.EndReason);
        Assert.Equal([Green], state.Winners);
    }

    [Fact]
    public void Tied_territory_leaders_share_victory()
    {
        var state = Rules.NewGame(Red);
        for (var p = 0; p < 4; p++)
        {
            state = state.WithReserve(p, 0);
        }

        for (var i = 0; i < 4; i++)
        {
            state = Rules.Pass(state);
        }

        Assert.Equal([Red, Blue, Gold, Green], state.Winners);
    }

    [Fact]
    public void Deploying_the_last_token_ends_by_territory()
    {
        var state = Rules.NewGame(Red);
        for (var p = 0; p < 4; p++)
        {
            state = state.WithReserve(p, 0);
        }

        state = state.WithReserve(Red, 1);

        var result = Rules.Play(state, new Move(1, 1, 1));

        Assert.Equal(EndReason.AllTokensDeployed, result.State.EndReason);
        Assert.Equal([Red], result.State.Winners); // Red owns 4 squares, others 1.
    }

    [Fact]
    public void Turn_order_is_clockwise()
    {
        var state = Rules.NewGame(Green);
        var order = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            order.Add(state.CurrentPlayer);
            state = Rules.Play(state, Rules.LegalMoves(state)[0]).State;
        }

        Assert.Equal([Green, Red, Blue, Gold], order);
        Assert.Equal(Green, state.CurrentPlayer);
    }

    [Fact]
    public void Finished_game_rejects_further_moves()
    {
        var state = Rules.NewGame(Red).WithToken(6, 0, new Token(Red, 1));
        var over = Rules.Play(state, new Move(7, 1, 2)).State;

        Assert.Throws<IllegalActionException>(() => Rules.Play(over, new Move(1, 1, 1)));
        Assert.Throws<IllegalActionException>(() => Rules.Pass(over));
    }
}
