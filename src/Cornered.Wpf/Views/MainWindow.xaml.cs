using System.Windows.Controls;
using System.Windows.Media;
using Cornered.Engine;
using Cornered.Wpf.ViewModels;
using ReactiveUI;

namespace Cornered.Wpf.Views;

public partial class MainWindow : ReactiveWindow<GameViewModel>
{
    public MainWindow()
    {
        InitializeComponent();
        DrawAxisLabels();

        this.WhenActivated(d =>
        {
            DataContext = ViewModel;
            d(this.OneWayBind(ViewModel, vm => vm.Title, v => v.TitleText.Text));
            d(this.OneWayBind(ViewModel, vm => vm.Message, v => v.MessageText.Text));
            d(this.OneWayBind(ViewModel, vm => vm.Result, v => v.ResultText.Text));
            d(this.BindCommand(ViewModel, vm => vm.PlaceCommand, v => v.PlaceButton));
            d(this.BindCommand(ViewModel, vm => vm.PassCommand, v => v.PassButton));
            d(this.BindCommand(ViewModel, vm => vm.NewGameCommand, v => v.NewGameButton));
        });
    }

    /// <summary>Intersection coordinates (0–8) along the top and left edges, matching the turn history.</summary>
    private void DrawAxisLabels()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
        for (var i = 0; i < GameState.PointsPerSide; i++)
        {
            var offset = GameViewModel.Origin + (i * GameViewModel.Step);
            AddLabel(i, offset - 4, 6);
            AddLabel(i, 12, offset - 9);
        }

        void AddLabel(int value, double left, double top)
        {
            var label = new TextBlock { Text = value.ToString(), Foreground = brush, FontSize = 12 };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            AxisLabels.Children.Add(label);
        }
    }
}
