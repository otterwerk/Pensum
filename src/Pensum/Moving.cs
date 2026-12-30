using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>Dragging items around, setting them aside, and taking the last move back.</summary>
internal sealed partial class MainWindow
{
    private static readonly DataFormat<string> Dragged = DataFormat.CreateStringApplicationFormat("pensum-item");

    // The item whose "waiting for" field is open, and what is typed in it.
    private int? _waitFor;
    private string _forWhat = "";

    /// <summary>Lets this be picked up with the mouse. A click still works: dragging starts after a few pixels.</summary>
    private void Draggable(Control control, Item item)
    {
        PointerPressedEventArgs? from = null;
        var at = default(Point);
        control.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
                (from, at) = (e, e.GetPosition(control));
        }, RoutingStrategies.Tunnel);
        control.AddHandler(PointerReleasedEvent, (_, _) => from = null, RoutingStrategies.Tunnel);
        control.AddHandler(PointerMovedEvent, async (_, e) =>
        {
            if (from is not { } start || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
                return;
            var moved = e.GetPosition(control) - at;
            if (Math.Abs(moved.X) < 8 && Math.Abs(moved.Y) < 8)
                return;
            from = null;
            var data = new DataTransfer();
            data.Add(DataTransferItem.Create(Dragged, item.Id.ToString()));
            Lift(control, item);
            try
            {
                await DragDrop.DoDragDropAsync(start, data, DragDropEffects.Move);
            }
            finally
            {
                SetDown(control);
            }
        }, RoutingStrategies.Tunnel);
    }

    // A copy of the entry that follows the pointer while it is dragged. The system shows nothing by itself.
    private Border? _ghost;

    private void FollowDrags()
    {
        DragDrop.SetAllowDrop(this, true); // so the copy also follows where nothing can be dropped
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!e.Handled)
                e.DragEffects = DragDropEffects.None;
            if (_ghost?.Parent is not Canvas layer)
                return;
            var at = e.GetPosition(layer);
            Canvas.SetLeft(_ghost, at.X + 14);
            Canvas.SetTop(_ghost, at.Y - 18);
            _ghost.IsVisible = true;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    internal void Lift(Control from, Item item)
    {
        if (OverlayLayer.GetOverlayLayer(from) is not { } layer)
            return;
        var title = Label(item.Title, 14, FontWeight.Medium);
        (title.TextTrimming, title.TextWrapping) = (TextTrimming.CharacterEllipsis, TextWrapping.NoWrap);
        _ghost = new Border
        {
            Name = "Dragging", Child = title, MaxWidth = 320, Padding = new(14, 9), CornerRadius = new(10), BorderThickness = new(2),
            BoxShadow = BoxShadows.Parse("0 6 18 0 #40000000"), Opacity = .95, IsHitTestVisible = false, IsVisible = false,
        }.Paint(Border.BackgroundProperty, "Bg").Paint(Border.BorderBrushProperty, "Edge");
        layer.Children.Add(_ghost);
        from.Opacity = .35;
    }

    internal void SetDown(Control from)
    {
        if (_ghost?.Parent is Canvas layer)
            layer.Children.Remove(_ghost);
        _ghost = null;
        from.Opacity = 1;
    }

    /// <summary>A place items can be dropped on.</summary>
    private void Zone(Control zone, Action<Item> drop)
    {
        // A panel without a background would only catch a drop over its children.
        if (zone is Panel { Background: null } panel)
            panel.Background = Brushes.Transparent;
        DragDrop.SetAllowDrop(zone, true);
        zone.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.DataTransfer.Contains(Dragged) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        });
        zone.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            e.Handled = true;
            if (int.TryParse(e.DataTransfer.TryGetValue(Dragged), out var id) && _planner.Find(id) is { Colleague: null } item)
                drop(item);
        });
    }

    /// <summary>What was just moved or ticked off, with a way back.</summary>
    private Control? UndoLine()
    {
        if (_planner.Moved is not var (item, count) || _planner.Find(item.Id) is null)
            return null;
        var text = count > 1 ? T($"{count} items moved.", $"{count} Einträge verschoben.")
            : item.Done ? T($"Done: {item.Title}", $"Erledigt: {item.Title}")
            : item.Waiting is not null ? T($"{item.Title}: waiting now.", $"{item.Title}: wartet jetzt.")
            : item.Place switch
            {
                Place.Today => T($"{item.Title}: moved to today.", $"{item.Title}: auf heute gelegt."),
                Place.Week => item.On is { } on
                    ? T($"{item.Title}: moved to {DayName(on)}.", $"{item.Title}: auf {DayName(on)} gelegt.")
                    : T($"{item.Title}: moved to this week.", $"{item.Title}: in diese Woche gelegt."),
                _ => T($"{item.Title}: back in the backlog.", $"{item.Title}: zurück im Backlog."),
            };
        var line = new DockPanel();
        var buttons = Row(6, Button("Undo", T("Undo", "Rückgängig"), _planner.Undo), Button("Forget", "✕", _planner.Forget).Say(T("Close", "Schließen")));
        DockPanel.SetDock(buttons, Dock.Right);
        var label = Label(text, 14);
        label.VerticalAlignment = VerticalAlignment.Center;
        line.Children.AddRange([buttons, label]);
        return new Border { Name = "UndoLine", Padding = new(24, 6), BorderThickness = new(0, 1, 0, 0), Child = line }.Paint(Border.BackgroundProperty, "Soft").Paint(Border.BorderBrushProperty, "Line");
    }

    /// <summary>In the details: waiting for someone, the day of the week, and a work item from a thought.</summary>
    private IEnumerable<Control> MoreActions(Item item)
    {
        if (item.Colleague is not null || item.Done)
            yield break;
        if (item.Place == Place.Week && item.Waiting is null && _planner.Plan.WeekDays)
        {
            var days = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
            days.Children.Add(Button("DayAny", T("Any day", "Irgendwann"), () => _planner.SetDay(item, null), main: item.On is null));
            foreach (var day in DaysLeftThisWeek().Skip(1))
            {
                var date = day;
                days.Children.Add(Button("Day" + (int)day.DayOfWeek + "x", DayName(day), () => _planner.SetDay(item, date), main: item.On == day));
            }
            yield return days;
        }
        if (_waitFor == item.Id)
        {
            var box = new TextBox { Name = "ForWhat", Text = _forWhat, PlaceholderText = T("For whom or what?", "Auf wen oder was?") }.Say(T("Waiting for", "Wartet auf"));
            box.TextChanged += (_, _) => _forWhat = box.Text ?? "";
            void Ok()
            {
                var words = _forWhat;
                (_waitFor, _forWhat, _open) = (null, "", null);
                _planner.Wait(item, words);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Ok(); };
            yield return box;
            yield return Row(8, Button("WaitOk", "OK", Ok, main: true), Button("WaitCancel", T("Cancel", "Abbrechen"), () => { _waitFor = null; Draw(); }));
        }
        else if (item.Kind != Kind.Review)
            yield return Button("WaitStart", item.Waiting is null ? T("Waiting for someone", "Wartet auf jemanden") : T("Change for whom", "Ändern, auf wen"),
                () => { (_waitFor, _forWhat) = (item.Id, item.Waiting ?? ""); Draw(); });
        if (item.Kind == Kind.Thought && _connection is not null && _planner.Plan.Azure is { } azure && !item.Sample)
        {
            foreach (var control in MakeWorkItem(item, azure))
                yield return control;
        }
    }

    private IEnumerable<Control> MakeWorkItem(Item thought, AzureSettings azure)
    {
        yield return Sub(T("Make it a work item", "Als Work Item anlegen"));
        if (!azure.Writes)
        {
            yield return Label(T("Allow changes in the settings first.", "Erlaube zuerst Änderungen in den Einstellungen."), 14, color: "Dim");
            yield break;
        }
        // The projects your items come from
        var projects = _planner.Plan.Items.Select(i => i.Project).Concat(azure.Queries.Select(q => q.Project)).Append(azure.NewProject)
            .Where(p => p.Length > 0).Distinct().Order().ToList();
        var project = new ComboBox { Name = "NewProject", ItemsSource = projects, SelectedItem = azure.NewProject.Length > 0 ? azure.NewProject : projects.FirstOrDefault(), MinWidth = 180 }.Say(T("Project", "Projekt"));
        var type = new TextBox { Name = "NewType", Text = azure.NewType, Width = 160 }.Say(T("Type, like Task", "Typ, wie Task"));
        yield return Row(8, project, type);
        yield return Button("MakeItem", T("Create it in Azure", "In Azure anlegen"), () => Run(async () =>
            await _connection!.MakeWorkItem(thought, project.SelectedItem as string ?? "", type.Text ?? "")));
    }
}
