using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pensum.Core;

/// <summary>The plan as one file in the data folder.</summary>
public sealed class Store(string folder)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private string File => Path.Combine(folder, "plan.json");

    /// <summary>The saved plan, or null on the first start. A file that can't be read is kept aside, never written over.</summary>
    public Plan? Load()
    {
        if (!System.IO.File.Exists(File))
            return null;
        try
        {
            return JsonSerializer.Deserialize<Plan>(System.IO.File.ReadAllText(File), Format);
        }
        catch (JsonException)
        {
            System.IO.File.Move(File, Path.Combine(folder, $"plan-unreadable-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
            return null;
        }
    }

    /// <summary>Written next to the old one first, so a crash in between loses nothing.</summary>
    public void Save(Plan plan)
    {
        Directory.CreateDirectory(folder);
        var next = File + ".new";
        System.IO.File.WriteAllText(next, JsonSerializer.Serialize(plan, Format));
        System.IO.File.Move(next, File, overwrite: true);
    }
}
