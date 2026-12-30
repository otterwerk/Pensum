using System.Globalization;

namespace Pensum.Core;

/// <summary>The language of the app. System is German on a German Windows, and English everywhere else.</summary>
public enum Language { System, English, German }

/// <summary>Both languages are written next to each other where a text is used, so neither can be missing or out of date.</summary>
public static class Texts
{
    private static readonly string[] EnglishDays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
    private static readonly string[] GermanDays = ["Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag"];

    public static bool German { get; private set; }

    public static void Use(Language language) =>
        German = language == Language.German || (language == Language.System && CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de");

    /// <summary>The text in the language of the app.</summary>
    public static string T(string english, string german) => German ? german : english;

    public static string DayName(DateOnly date) => (German ? GermanDays : EnglishDays)[((int)date.DayOfWeek + 6) % 7];

    private static readonly string[] EnglishMonths = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] GermanMonths = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    /// <summary>"30 December", in German "30. Dezember".</summary>
    public static string DayOfYear(DateOnly date) => German ? $"{date.Day}. {GermanMonths[date.Month - 1]}" : $"{date.Day} {EnglishMonths[date.Month - 1]}";

    /// <summary>The calendar week, "week 53" or "KW 53".</summary>
    public static string WeekNumber(DateOnly date) => $"{(German ? "KW" : "week")} {ISOWeek.GetWeekOfYear(date.ToDateTime(default))}";

    /// <summary>2.5 → "2.5 h", in German "2,5 h"; 0.5 → "30 min"</summary>
    public static string Hours(double hours)
    {
        if (hours > 0 && hours < 1)
            return $"{Math.Round(hours * 60)} min";
        var number = Math.Round(hours, 1).ToString("0.#", CultureInfo.InvariantCulture);
        return (German ? number.Replace('.', ',') : number) + " h";
    }
}
