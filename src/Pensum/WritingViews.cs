using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal sealed partial class MainWindow
{
    // The button that waits for its comment, and what is typed so far.
    private (int Item, string Button)? _asking;
    private string _words = "";

    /// <summary>Your buttons for an item, and taking over a colleague's.</summary>
    private IEnumerable<Control> AzureActions(Item item)
    {
        if (_connection is null || !_connection.CanChange(item))
            yield break;
        if (item.Colleague is not null)
        {
            yield return Button("TakeOver", T("Take it over", "Übernehmen"), () => Run(async () =>
            {
                _open = null;
                await _connection.TakeOver(item);
            }));
            yield break;
        }
        var buttons = _planner.Plan.Azure!.Buttons.Where(b => b.Name.Trim().Length > 0).ToList();
        if (buttons.Count == 0 || item.Done)
            yield break;
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var action in buttons)
            row.Children.Add(Button("Action" + action.Id, action.Name, () =>
            {
                if (action.Asks)
                {
                    (_asking, _words) = ((item.Id, action.Id), "");
                    Draw();
                }
                else
                    Run(async () => await _connection.Press(item, action));
            }));
        yield return row;
        if (_asking is { } asked && asked.Item == item.Id && buttons.Find(b => b.Id == asked.Button) is { } waiting)
        {
            var box = new TextBox { Name = "Words", Text = _words, PlaceholderText = T("Your comment", "Dein Kommentar"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap }.Say(T("Comment", "Kommentar"));
            box.TextChanged += (_, _) => _words = box.Text ?? "";
            yield return box;
            yield return Row(8, Button("Send", waiting.Name, () =>
            {
                var words = _words;
                (_asking, _words) = (null, "");
                Run(async () => await _connection.Press(item, waiting, words));
            }, main: true), Button("CancelSend", T("Cancel", "Abbrechen"), () => { _asking = null; Draw(); }));
        }
    }

    /// <summary>In the settings: whether Pensum may change items, and your buttons.</summary>
    private Control Changes(AzureSettings azure)
    {
        var column = Column(10, Sub(T("Changes in Azure", "Änderungen in Azure")));
        var writes = new ToggleSwitch { Name = "Writes", IsChecked = azure.Writes, OnContent = T("Allowed", "Erlaubt"), OffContent = T("Off", "Aus") }.Say(T("Let Pensum change items", "Pensum darf Einträge ändern"));
        writes.IsCheckedChanged += (_, _) =>
        {
            azure.Writes = writes.IsChecked == true;
            _planner.Save();
        };
        column.Children.Add(Label(T("When allowed, a free item is assigned to you when it enters your day, and given up again when you take it out. Your buttons do what you set for them. Try it on a test project first.",
            "Wenn erlaubt, wird dir ein freier Eintrag zugewiesen, sobald er in deinen Tag kommt, und wieder freigegeben, wenn du ihn herausnimmst. Deine Knöpfe tun, was du für sie festlegst. Probier es zuerst an einem Testprojekt."), 14, color: "Dim"));
        column.Children.Add(writes);
        if (!azure.Writes)
            return column;

        void Replace(List<ActionButton> with)
        {
            azure.Buttons = with;
            _planner.Save();
        }
        column.Children.Add(Row(8, Label(T("Start with a set", "Mit einem Satz beginnen")),
            Button("ForTesting", T("Testing", "Testen"), () => Replace(ActionButton.ForTesting())),
            Button("ForDevelopment", T("Development", "Entwicklung"), () => Replace(ActionButton.ForDevelopment()))));
        foreach (var action in azure.Buttons)
        {
            TextBox Part(string name, string label, string value, Action<string> set, double width = 200)
            {
                var box = new TextBox { Name = name + action.Id, Text = value, Width = width, PlaceholderText = label }.Say(label);
                // Saved when you leave the field, so the page isn't drawn anew while you type.
                box.LostFocus += (_, _) =>
                {
                    if (box.Text != value)
                    {
                        set(box.Text ?? "");
                        _planner.Save();
                    }
                };
                return box;
            }
            var asks = new CheckBox { Name = "Asks" + action.Id, IsChecked = action.Asks, Content = T("Asks for a comment", "Fragt nach einem Kommentar") };
            asks.IsCheckedChanged += (_, _) => { action.Asks = asks.IsChecked == true; _planner.Save(); };
            var give = new ComboBox
            {
                Name = "GiveTo" + action.Id, SelectedIndex = (int)action.GiveTo, MinWidth = 200,
                ItemsSource = new[] { T("Assignment stays", "Zuweisung bleibt"), T("Free it", "Freigeben"), T("Back to who resolved it", "Zurück an wer es gelöst hat"), T("To a person", "An eine Person") },
            }.Say(T("Assign to", "Zuweisen an"));
            give.SelectionChanged += (_, _) => { action.GiveTo = (GiveTo)give.SelectedIndex; _planner.Save(); };
            var fields = new WrapPanel
            {
                ItemSpacing = 8, LineSpacing = 8,
                Children =
                {
                    Part("Name", T("Name of the button", "Name des Knopfs"), action.Name, v => action.Name = v),
                    Part("State", T("New state", "Neuer Status"), action.State, v => action.State = v, 140),
                    Part("Tag", T("Add tag", "Tag hinzufügen"), action.Tag, v => action.Tag = v, 140),
                    Part("Comment", T("Comment", "Kommentar"), action.Comment, v => action.Comment = v),
                    give,
                },
            };
            if (action.GiveTo == GiveTo.Person)
                fields.Children.Add(Part("Person", T("Their email in Azure", "Ihre E-Mail in Azure"), action.Person, v => action.Person = v, 240));
            fields.Children.Add(asks);
            fields.Children.Add(Button("Drop" + action.Id, T("Remove", "Entfernen"), () => Replace([.. azure.Buttons.Where(b => b != action)])));
            column.Children.Add(Card(fields));
        }
        column.Children.Add(Button("AddButton", T("Add a button", "Knopf hinzufügen"), () => Replace([.. azure.Buttons, new() { Name = T("New button", "Neuer Knopf") }])));
        return column;
    }
}
