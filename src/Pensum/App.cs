using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using OtterKit;
using OtterKit.App;
using Pensum.Core.Dockhand;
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
            var saved = store.Load();
            var plan = saved ?? Samples.Plan(DateOnly.FromDateTime(clock.GetLocalNow().DateTime), Language.System);
            plan.Welcomed = saved?.Welcomed ?? false;
            var planner = new Planner(plan, clock);
            planner.Changed += () => store.Save(plan);
            planner.Written += () => store.Save(plan);
            var connection = new Connection(planner, new TokenStore(), AzureClient.Web(), clock);
            var updates = new Updates("otterwerk/Pensum", Program.Version, Program.DataFolder, known: saved is not null);
            // The new version takes over from here.
            updates.Leave += () => Dispatcher.UIThread.Post(() => desktop.Shutdown());
            var window = new MainWindow(planner, connection, updates);
            desktop.MainWindow = window;
            var deck = new DeckLink(planner, window, work => Dispatcher.UIThread.Post(work), AppStart.Command(otherwise: "pensum", alwaysQuoted: true));
            window.Deck = deck;
            deck.Start();
            if (Autostart.Available)
                window.Startup = new Autostart();
            var atWork = new ClockSignal();
            window.AtWork = () => atWork.Read(DateTimeOffset.Now);
            // Started with the computer: out of the way until you want it, or until you clock in.
            if (desktop.Args?.Contains(Program.Background) == true)
                window.WindowState = WindowState.Minimized;
            void Show()
            {
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
            }
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            look.Tick += (_, _) =>
            {
                if (window.LookAtClock())
                    Show();
            };
            look.Start();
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
            window.Opened += async (_, _) =>
            {
                if (window.LookAtClock())
                    Show();
                await connection.Refresh();
            };
            _ = updates.KeepLookingAsync();
            _ = Program.ListenForSecondStart(Show);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
