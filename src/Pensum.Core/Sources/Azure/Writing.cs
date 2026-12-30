using System.Text.Json.Nodes;

namespace Pensum.Core;

/// <summary>Everything Pensum changes in Azure DevOps. Nothing of it happens unless you allowed it.</summary>
public sealed partial class Connection
{
    private bool _reconciling;
    /// <summary>Items Azure said no to. Asked again after the next look.</summary>
    private readonly HashSet<int> _refused = [];

    /// <summary>What Azure said when the last change didn't work, or null.</summary>
    public string? Refused { get; private set; }

    /// <summary>Ends when the assigning that follows the last change of your plan is done.</summary>
    public Task Settled { get; private set; } = Task.CompletedTask;

    public bool Writes => Settings is { Writes: true };

    public void Dismiss()
    {
        Refused = null;
        Changed?.Invoke();
    }

    /// <summary>A work item of Azure that can be changed.</summary>
    public bool CanChange(Item item) => Writes && !item.Sample && item.Number is not null && item.Kind is not (Kind.Thought or Kind.Review);

    // What your plan says, against who has the item in Azure.
    private bool Wants(Item i) => CanChange(i) && !_refused.Contains(i.Number!.Value) && !i.Done && !Sync.Finished.Contains(i.State)
        && (i.Place == Place.Today ? !i.Mine && i.Colleague is null : i.Claimed && i.Mine);

    /// <summary>Assigns free items of your day to you, and gives up the ones you took out again.</summary>
    public async Task Reconcile()
    {
        if (_reconciling || !Writes)
            return;
        _reconciling = true;
        try
        {
            while (planner.Plan.Items.FirstOrDefault(Wants) is { } item)
            {
                var claim = item.Place == Place.Today;
                await Write(item, now =>
                {
                    // Somebody was faster.
                    if (claim && now.Colleague is not null || !claim && !now.Mine)
                        return null;
                    return new Dictionary<string, string> { ["System.AssignedTo"] = claim ? Settings!.MyAccount : "" };
                }, done: () => item.Claimed = claim);
            }
        }
        finally
        {
            _reconciling = false;
        }
    }

    /// <summary>Assigns a colleague's item to you and puts it in your day.</summary>
    public async Task<bool> TakeOver(Item item)
    {
        if (!CanChange(item))
            return false;
        var done = await Write(item, _ => new Dictionary<string, string> { ["System.AssignedTo"] = Settings!.MyAccount }, () => item.Claimed = false);
        if (done)
            planner.Move(item, Place.Today);
        return done;
    }

    /// <summary>Turns a thought into a work item that is assigned to you. Where it is in your plan stays.</summary>
    public async Task<bool> MakeWorkItem(Item thought, string project, string type)
    {
        if (!Writes || Client() is not { } client || Settings is not { } settings || thought.Kind != Kind.Thought || thought.Sample
            || string.IsNullOrWhiteSpace(project) || string.IsNullOrWhiteSpace(type))
            return false;
        // A second click while the first one is on its way must not make a second item.
        if (!_making.Add(thought.Id))
            return false;
        await _turn.WaitAsync();
        try
        {
            var made = Sync.Read(await client.Create(project.Trim(), type.Trim(), new Dictionary<string, string>
            {
                ["System.Title"] = thought.Title,
                ["System.AssignedTo"] = settings.MyAccount,
            }), settings);
            (thought.Kind, thought.Number, thought.Type, thought.Project, thought.Link, thought.InLists) = (made.Kind, made.Number, made.Type, made.Project, made.Link, [Lists.Mine]);
            Take(thought, made);
            (settings.NewProject, settings.NewType, Refused) = (made.Project, made.Type ?? type.Trim(), null);
            planner.Save();
            return true;
        }
        catch (AzureException e)
        {
            Refused = $"{thought.Title}: {Reason(e)}";
            return false;
        }
        finally
        {
            _making.Remove(thought.Id);
            _turn.Release();
            Changed?.Invoke();
        }
    }

    private readonly HashSet<int> _making = [];

    private static string Reason(AzureException e) => e.Problem switch
    {
        AzureProblem.NotAllowed or AzureProblem.Token => Texts.T("Your token or account isn't allowed to change it. Changes need Work Items: Read & write.", "Dein Token oder Konto darf das nicht ändern. Änderungen brauchen Work Items: Read & write."),
        AzureProblem.Offline => Texts.T("Azure DevOps can't be reached.", "Azure DevOps ist nicht erreichbar."),
        _ => e.Message,
    };

    /// <summary>Does what one of your buttons says. <paramref name="comment"/> is used by buttons that ask.</summary>
    public async Task<bool> Press(Item item, ActionButton button, string comment = "")
    {
        if (!CanChange(item))
            return false;
        return await Write(item, now =>
        {
            Dictionary<string, string> fields = [];
            if (button.State.Trim() is { Length: > 0 } state)
                fields["System.State"] = state;
            if ((button.Asks ? comment : button.Comment).Trim() is { Length: > 0 } words)
                fields["System.History"] = System.Net.WebUtility.HtmlEncode(words);
            if (button.Tag.Trim() is { Length: > 0 } tag)
            {
                var tags = (now.Fields.GetValueOrDefault("Tags") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                fields["System.Tags"] = string.Join("; ", tags.Append(tag).Distinct(StringComparer.OrdinalIgnoreCase));
            }
            var to = button.GiveTo switch
            {
                GiveTo.Nobody => "",
                GiveTo.Resolver => now.Resolver ?? now.Creator,
                GiveTo.Person => button.Person.Trim() is { Length: > 0 } person ? person : null,
                _ => null,
            };
            if (to is not null)
                fields["System.AssignedTo"] = to;
            return fields.Count > 0 ? fields : null;
        }, () =>
        {
            item.Claimed = false;
            // Your part is done, whether the item is finished or goes to somebody else. Set before the plan is
            // saved, so a freed item of today is not taken again.
            if (button.State.Trim().Length > 0 || button.GiveTo != GiveTo.Keep)
                (item.Done, item.StoppedAt) = (true, null);
        });
    }

    // Looks at the item first, and changes it only if it is still as seen.
    private async Task<bool> Write(Item item, Func<Item, Dictionary<string, string>?> change, Action done)
    {
        if (Client() is not { } client || Settings is not { } settings)
            return false;
        var number = item.Number!.Value;
        await _turn.WaitAsync();
        try
        {
            var seen = await client.Item(number);
            var fields = change(Sync.Read(seen, settings));
            var answer = fields is null ? seen : await client.Change(number, (int)seen["rev"]!, fields);
            Take(item, Sync.Read(answer, settings));
            if (fields is null)
            {
                _refused.Add(number);
                item.Claimed = false;
            }
            else
            {
                done();
                Refused = null;
            }
            planner.Save();
            return fields is not null;
        }
        catch (AzureException e)
        {
            _refused.Add(number);
            Refused = $"{item.Title}: {Reason(e)}";
            return false;
        }
        finally
        {
            _turn.Release();
            Changed?.Invoke();
        }
    }

    private static void Take(Item item, Item now)
    {
        (item.State, item.Mine, item.Colleague, item.Fields, item.Title) = (now.State, now.Mine, now.Colleague, now.Fields, now.Title);
    }
}
