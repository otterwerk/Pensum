using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Pensum.Core;

namespace Pensum;

internal sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Look.Apply(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var clock = TimeProvider.System;
            var store = new Store(Program.DataFolder);
            var plan = store.Load() ?? Samples.Plan(DateOnly.FromDateTime(clock.GetLocalNow().DateTime), Language.System);
            var planner = new Planner(plan, clock);
            planner.Changed += () => store.Save(plan);
            var window = new MainWindow(planner);
            desktop.MainWindow = window;
            // The app may stay open over night.
            var minute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            minute.Tick += (_, _) => planner.NewDay();
            minute.Start();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
