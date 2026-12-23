using System.Windows.Input;
using Cornered.Engine;
using Cornered.Wpf.ViewModels;
using Microsoft.Reactive.Testing;

namespace Cornered.Tests;

public class GameViewModelTests
{
    private static readonly TimeSpan AiDelay = TimeSpan.FromMilliseconds(100);

    private static (GameViewModel Vm, TestScheduler Scheduler) Create(int seed = 3)
    {
        var scheduler = new TestScheduler();
        return (new GameViewModel(scheduler, aiDelay: AiDelay, seed: seed), scheduler);
    }

    private static void Run<T>(ICommand command, T parameter)
    {
        Assert.True(command.CanExecute(parameter), "command should be executable");
        command.Execute(parameter);
    }

    [Fact]
    public void Board_projects_64_squares_and_81_points_with_glowing_opening_moves()
    {
        var (vm, _) = Create();

        Assert.Equal(64, vm.Squares.Count);
        Assert.Equal(81, vm.Points.Count);
        Assert.Equal(3, vm.Points.Count(p => p.IsLegal));
        Assert.Equal(4, vm.Points.Count(p => p.Kind == PointKind.Flag));
    }

    [Theory]
    [InlineData(1, "Rock")]
    [InlineData(2, "Paper")]
    [InlineData(3, "Scissors")]
    public void Human_selects_a_point_chooses_a_strength_and_places(int value, string name)
    {
        var (vm, _) = Create();
        var mover = vm.State.CurrentPlayer;
        var target = vm.Points.Single(p => p.IsLegal && p.X is > 0 and < 8 && p.Y is > 0 and < 8);

        Run(vm.SelectPointCommand, target);
        Assert.Equal((target.X, target.Y), vm.SelectedPoint);
        Assert.Equal([true, true, true], vm.ValueOptions.Select(o => o.IsAvailable));
        Assert.Equal([1, 2, 3], vm.ValueOptions.Select(o => o.Value));
        Assert.Equal(["Rock", "Paper", "Scissors"], vm.ValueOptions.Select(o => o.Name));
        Assert.True(vm.Points.Single(p => p.Index == target.Index).IsSelected);
        Assert.Contains("can place Rock, Paper, Scissors", vm.Points.Single(p => p.Index == target.Index).Hint);

        Run(vm.ChooseValueCommand, value);
        Run<object?>(vm.PlaceCommand, null);

        var placed = vm.Points.Single(p => p.Index == target.Index);
        Assert.Equal(PointKind.Regular, placed.Kind);
        Assert.Equal(value, placed.Value);
        Assert.Contains(name, placed.Hint);
        Assert.Equal(value, vm.State.TokenAt(target.X, target.Y)?.Value);
        Assert.True(placed.IsLastMove);
        Assert.Null(vm.SelectedPoint);
        Assert.Equal(Rules.NextPlayer(mover), vm.State.CurrentPlayer);
        Assert.Equal(9, vm.Seat(mover).Reserve);
        Assert.Equal(4, vm.Seat(mover).Territory);
        Assert.Contains($"placed {name}", vm.LogEntries[0]);
    }

    [Fact]
    public void Pass_is_unavailable_while_a_legal_placement_exists()
    {
        var (vm, _) = Create();

        Assert.False(((ICommand)vm.PassCommand).CanExecute(null));
        Assert.False(((ICommand)vm.PlaceCommand).CanExecute(null));
    }

    [Fact]
    public void Hint_explains_why_a_point_is_not_playable()
    {
        var (vm, _) = Create();
        var player = Rules.PlayerNames[vm.State.CurrentPlayer];

        var centre = vm.Points.Single(p => p.X == 4 && p.Y == 4);

        Assert.False(centre.IsLegal);
        Assert.Contains($"{player} owns none of the surrounding squares", centre.Hint);
    }

    [Fact]
    public void Bot_seat_moves_after_its_delay()
    {
        var (vm, scheduler) = Create();
        var bot = vm.State.CurrentPlayer;
        vm.Seat(bot).Controller = SeatController.Heuristic;

        Assert.Contains("thinking", vm.Message);
        Assert.False(((ICommand)vm.SelectPointCommand).CanExecute(vm.Points[0]));

        scheduler.AdvanceBy(AiDelay.Ticks - 1);
        Assert.Equal(bot, vm.State.CurrentPlayer);

        scheduler.AdvanceBy(1);
        Assert.Equal(9, vm.Seat(bot).Reserve);
        Assert.Equal(Rules.NextPlayer(bot), vm.State.CurrentPlayer);
    }

    [Fact]
    public void Four_bots_play_a_complete_game()
    {
        var (vm, scheduler) = Create();
        foreach (var seat in vm.Seats)
        {
            seat.Controller = seat.Player % 2 == 0 ? SeatController.Heuristic : SeatController.Evolved;
        }

        for (var i = 0; i < 2000 && !vm.State.IsOver; i++)
        {
            scheduler.AdvanceBy(AiDelay.Ticks);
        }

        Assert.True(vm.State.IsOver);
        Assert.NotNull(vm.Result);
        Assert.Contains(vm.Seats, s => s.IsWinner);
        Assert.Equal("Game over", vm.Title);
    }
}
