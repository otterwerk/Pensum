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
            var connection = new Connection(planner, new TokenStore(), AzureClient.Web(), clock);
            var window = new MainWindow(planner, connection);
            desktop.MainWindow = window;
            // The app may stay open over night.
            var minute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            var minutes = 0;
            minute.Tick += async (_, _) =>
            {
                planner.NewDay();
                if (++minutes % 5 == 0)
                    await connection.Refresh();
            };
            minute.Start();
            window.Opened += async (_, _) => await connection.Refresh();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
