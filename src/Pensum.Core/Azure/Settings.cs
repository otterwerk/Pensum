using System.Text.RegularExpressions;

namespace Pensum.Core;

/// <summary>What is saved about the connection. The token is not part of it.</summary>
public sealed class AzureSettings
{
    public string Organization { get; set; } = "";
    /// <summary>Your id and name in Azure DevOps.</summary>
    public string Me { get; set; } = "";
    public string MyName { get; set; } = "";
    /// <summary>When the token stops working, as you entered it. Azure doesn't tell an app.</summary>
    public DateOnly? Expires { get; set; }
    /// <summary>The queries you added, one backlog list each.</summary>
    public List<QueryList> Queries { get; set; } = [];
    /// <summary>For a project, the field its board keeps the hours in.</summary>
    public Dictionary<string, string> HoursFields { get; set; } = [];
    /// <summary>The names of all number fields of the organization.</summary>
    public Dictionary<string, string> NumberFields { get; set; } = [];

    public static readonly string[] UsualHoursFields = ["Microsoft.VSTS.Scheduling.RemainingWork", "Microsoft.VSTS.Scheduling.OriginalEstimate"];
}

/// <summary>A query of Azure DevOps that is shown as a list.</summary>
public sealed class QueryList
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Project { get; set; } = "";
    /// <summary>Only needed for queries that speak of a team, like the current iteration.</summary>
    public string? Team { get; set; }
}

/// <summary>Reads what people paste: the organization, or the address of a query.</summary>
public static partial class AzureLinks
{
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-]{0,49}$")] private static partial Regex Name();

    /// <summary>"contoso" from the name, https://dev.azure.com/contoso/… or https://contoso.visualstudio.com/…, or null.</summary>
    public static string? Organization(string text)
    {
        text = text.Trim().TrimEnd('/');
        if (Name().IsMatch(text))
            return text;
        if (!Uri.TryCreate(text.Contains("://") ? text : "https://" + text, UriKind.Absolute, out var uri))
            return null;
        var name = uri.Host.Equals("dev.azure.com", StringComparison.OrdinalIgnoreCase) ? uri.Segments.ElementAtOrDefault(1)?.Trim('/')
            : uri.Host.EndsWith(".visualstudio.com", StringComparison.OrdinalIgnoreCase) ? uri.Host.Split('.')[0] : null;
        return name is not null && Name().IsMatch(name) ? name : null;
    }

    /// <summary>The query behind an address like …/{project}/_queries/query/{id}/, if it belongs to this organization.</summary>
    public static (string Project, string Id)? Query(string address, string organization)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) || !string.Equals(Organization(address), organization, StringComparison.OrdinalIgnoreCase))
            return null;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToList();
        var at = parts.IndexOf("_queries");
        var first = uri.Host.Equals("dev.azure.com", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (at <= first)
            return null;
        var id = parts.Skip(at + 1).Select(p => Guid.TryParse(p, out var g) ? g.ToString() : null).FirstOrDefault(g => g is not null);
        return id is null ? null : (parts[first], id);
    }
}
