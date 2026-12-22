using System.IO;
using System.Reactive.Concurrency;
using System.Windows;
using Cornered.Engine.Ai;
using Cornered.Wpf.ViewModels;
using Cornered.Wpf.Views;
using ReactiveUI;
using ReactiveUI.Builder;

namespace Cornered.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _ = RxAppBuilder.CreateReactiveUIBuilder()
            .WithWpf()
            .Build();

        var weightsPath = Path.Combine(AppContext.BaseDirectory, "weights", "evolved.json");
        var evolved = File.Exists(weightsPath) ? HeuristicWeights.Load(weightsPath) : null;

        // Bot turns are timed on the WPF dispatcher so they update bound collections on the UI thread.
        var uiScheduler = new SynchronizationContextScheduler(SynchronizationContext.Current!);
        var window = new MainWindow { ViewModel = new GameViewModel(uiScheduler, evolved) };
        MainWindow = window;
        window.Show();
    }
}
