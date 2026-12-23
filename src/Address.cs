using System.Globalization;

namespace CalendarWidget;

/// <summary>Google Calendar page addresses: calendar.google.com/calendar/u/0/r/{view}/{y}/{m}/{d}</summary>
static class Address
{
    public const string Host = "calendar.google.com";
    public const string SignIn = "https://accounts.google.com/ServiceLogin?continue=https%3A%2F%2Fcalendar.google.com%2Fcalendar%2Fr%2Fweek";
    public static readonly (string Key, string Name)[] Views = [("day", "Day"), ("week", "Week"), ("month", "Month"), ("agenda", "Schedule")];

    public static bool IsView(string? v) => Views.Any(x => x.Key == v);

    public static string For(string view, DateTime d) =>
        string.Create(CultureInfo.InvariantCulture, $"https://{Host}/calendar/u/0/r/{view}/{d.Year}/{d.Month}/{d.Day}");

    public static DateTime Move(string view, DateTime d, int step) => view switch
    {
        "day" => d.AddDays(step),
        "month" => d.AddMonths(step),
        _ => d.AddDays(7 * step),
    };

    public static bool IsCalendar(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Host == Host;

    /// <summary>Scrolling in Month view changes month inside the page, so read back where it is.
    /// Google leaves the date out when it is today.</summary>
    public static bool TryRead(string? url, DateTime today, out string view, out DateTime date)
    {
        view = ""; date = today;
        if (!IsCalendar(url)) return false;
        var p = new Uri(url!).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        int r = Array.IndexOf(p, "r");
        if (r < 0 || r + 1 >= p.Length || !IsView(p[r + 1])) return false;
        view = p[r + 1];
        if (r + 4 < p.Length)
            return DateTime.TryParseExact($"{p[r + 2]}/{p[r + 3]}/{p[r + 4]}", "yyyy/M/d", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        return true;
    }
}
