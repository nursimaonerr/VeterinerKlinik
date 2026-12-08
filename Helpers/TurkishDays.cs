using System.Globalization;

namespace VeterinerKlinik.Helpers;

// DayOfWeek değerlerini Türkçe gösterir ve haftayı Pazartesi'den başlatır
// (.NET'te hafta Pazar = 0 ile başlar).
public static class TurkishDays
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static readonly DayOfWeek[] Week =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    };

    public static string Name(DayOfWeek day) => Tr.DateTimeFormat.GetDayName(day);

    // Kısa ad: Pzt, Sal, Çar ...
    public static string Short(DayOfWeek day) => Tr.DateTimeFormat.GetAbbreviatedDayName(day);

    // Sıralama anahtarı: Pazartesi = 0 ... Pazar = 6
    public static int Order(DayOfWeek day) => ((int)day + 6) % 7;
}
