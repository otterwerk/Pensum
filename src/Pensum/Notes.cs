using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>Your own checklist and notes on an item, and what the focus view shows about it.</summary>
internal sealed partial class MainWindow
{
    // A step that is typed but not added yet.
    private (int Item, string Text) _step;
    private DispatcherTimer? _writing;

    private void WriteNotes()
    {
        if (_writing is not { IsEnabled: true })
            return;
        _writing.Stop();
        _planner.Write();
    }

    /// <summary><paramref name="where"/> tells the fields of the focus view and of the details apart.</summary>
    private IEnumerable<Control> YourOwn(Item item, string where)
    {
        var steps = Column(2);
        var done = item.Steps.Count(s => s.Done);
        steps.Children.Add(Sub(item.Steps.Count == 0 ? T("Your checklist", "Deine Checkliste") : T($"Your checklist, {done} of {item.Steps.Count} done", $"Deine Checkliste, {done} von {item.Steps.Count} erledigt")));
        for (var i = 0; i < item.Steps.Count; i++)
        {
            var step = item.Steps[i];
            var text = Label(step.Text, 15, color: step.Done ? "Dim" : "Ink");
            if (step.Done)
                text.TextDecorations = TextDecorations.Strikethrough;
            var box = new CheckBox { Name = $"{where}Step{i}", IsChecked = step.Done, Content = text, MinHeight = 32 }.Say(step.Text);
            box.IsCheckedChanged += (_, _) => _planner.TickStep(step, box.IsChecked == true);
            var remove = Plain($"{where}RemoveStep{i}", Label("✕", 13, color: "Dim"), () => _planner.RemoveStep(item, step)).Say(T($"Remove: {step.Text}", $"Entfernen: {step.Text}"));
            var line = new DockPanel();
            DockPanel.SetDock(remove, Dock.Right);
            line.Children.AddRange([remove, box]);
            steps.Children.Add(line);
        }
        var next = new TextBox { Name = where + "NewStep", Text = _step.Item == item.Id ? _step.Text : "", PlaceholderText = T("Next step", "Nächster Schritt") }.Say(T("Next step", "Nächster Schritt"));
        next.TextChanged += (_, _) => _step = (item.Id, next.Text ?? "");
        void Add(bool already)
        {
            var text = next.Text ?? "";
            _step = default;
            _planner.AddStep(item, text, already);
        }
        next.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(false); };
        var buttons = Row(6, Button(where + "AddStep", T("Add", "Hinzufügen"), () => Add(false)), Button(where + "AddDone", T("Already done", "Schon erledigt"), () => Add(true)));
        buttons.Margin = new(6, 0, 0, 0);
        DockPanel.SetDock(buttons, Dock.Right);
        steps.Children.Add(new DockPanel { Margin = new(0, 4, 0, 0), Children = { buttons, next } });
        yield return steps;

        var notes = new TextBox
        {
            Name = where + "Notes", Text = item.Notes, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 84, MaxHeight = 320,
            PlaceholderText = T("Anything you want to remember. Only you see it.", "Was du dir merken willst. Siehst nur du."), VerticalContentAlignment = VerticalAlignment.Top,
        }.Say(T("Your notes", "Deine Notizen"));
        notes.TextChanged += (_, _) =>
        {
            if (item.Notes == (notes.Text ?? ""))
                return;
            item.Notes = notes.Text ?? "";
            // Saved when you pause, not with every letter.
            if (_writing is null)
            {
                _writing = new() { Interval = TimeSpan.FromSeconds(1) };
                _writing.Tick += (_, _) => WriteNotes();
            }
            _writing.Stop();
            _writing.Start();
        };
        yield return Column(4, Sub(T("Your notes", "Deine Notizen")), notes);
    }

    /// <summary>What Azure says about the item you are on, or null when there is nothing.</summary>
    private Control? About(Item item)
    {
        if (item.Number is null)
            return null;
        LoadComments(item);
        var facts = new WrapPanel { ItemSpacing = 18, LineSpacing = 6 };
        void Fact(string name, string value)
        {
            if (value.Length > 0)
                facts.Children.Add(Column(0, Label(name, 12.5, color: "Dim"), Label(value, 14.5)));
        }
        Fact(T("State", "Status"), item.State);
        Fact(T("Priority", "Priorität"), item.Priority?.ToString() ?? "");
        if (Planning.ReleaseOf(_planner, item) is { } release)
            Fact("Release", $"{release.Name}, {release.Due:d}");
        foreach (var name in new[] { "Iteration", "Area", "Tags" })
            Fact(name, item.Fields.GetValueOrDefault(name) ?? "");
        var column = Column(12, facts);
        if (item.Description.Length > 0)
        {
            var text = Label(item.Description, 14.5);
            (text.MaxLines, text.TextTrimming) = (14, TextTrimming.WordEllipsis);
            column.Children.Add(Column(4, Sub(T("Description", "Beschreibung")), text));
        }
        if (_comments.TryGetValue(item.Id, out var comments) && comments.Count > 0)
        {
            var newest = Column(8, Sub(T("Latest comments", "Letzte Kommentare")));
            foreach (var (author, at, said) in comments.OrderByDescending(c => c.At).Take(2))
            {
                var words = Label(said, 14);
                (words.MaxLines, words.TextTrimming) = (4, TextTrimming.WordEllipsis);
                newest.Children.Add(Column(1, Label($"{author} · {at.LocalDateTime:d}", 13, color: "Dim"), words));
            }
            column.Children.Add(newest);
        }
        var more = Button("Everything", T("Show everything", "Alles zeigen"), () => Open(item));
        more.HorizontalAlignment = HorizontalAlignment.Left;
        column.Children.Add(more);
        return column;
    }
}
