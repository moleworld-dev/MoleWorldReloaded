using System.Globalization;

namespace MoleWorld.Client.Tasks;

internal sealed record FestivalStory(string Name, string Series, int Chapter);

internal static class FestivalCalendar
{
    internal static readonly FestivalStory[] Stories =
    [
        new("妇女节", "vip", 1), new("植树节", "vip", 2), new("端午节", "time", 1), new("新会员委托", "vip", 3)
    ];
    private static readonly ChineseLunisolarCalendar Lunar = new();

    internal static DateOnly LocalDate(DateTimeOffset now) => DateOnly.FromDateTime(new DateTime(
        Math.Min(DateTime.MaxValue.Ticks, now.UtcTicks + 8 * TimeSpan.TicksPerHour)));

    internal static DateOnly? DragonBoatDate(int year)
    {
        if (year < Lunar.GetYear(Lunar.MinSupportedDateTime) || year > Lunar.GetYear(Lunar.MaxSupportedDateTime)) return null;
        int leapMonth = Lunar.GetLeapMonth(year);
        // BCL month numbers include the inserted leap month. A leap fifth month
        // has index 6; the festival belongs to the preceding regular fifth month.
        int regularMay = leapMonth is > 0 and <= 5 ? 6 : 5;
        return DateOnly.FromDateTime(Lunar.ToDateTime(year, regularMay, 5, 0, 0, 0, 0));
    }

    internal static bool CanRead(int index, DateOnly date, bool clubOpen) => index switch
    {
        0 => date.Month == 3 && date.Day == 8,
        1 => date.Month == 3 && date.Day == 12,
        2 => DragonBoatDate(date.Year) == date,
        3 => clubOpen,
        _ => false
    };
}
