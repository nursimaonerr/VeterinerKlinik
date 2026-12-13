using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Helpers;

// Bir hekimin belirli bir gündeki randevu alınabilir saatlerini hesaplar.
// Veritabanına dokunmaz: gerekli veriyi dışarıdan alır, bu yüzden mantığı tek başına okunup test edilebilir.
public static class AvailabilityCalculator
{
    public const int StepMinutes = 15;   // saat seçenekleri 09:00, 09:15, 09:30 ... şeklinde ilerler
    public const int MaxDaysAhead = 30;  // en fazla 30 gün sonrasına randevu alınabilir

    public static List<DateTime> FreeSlots(
        DateTime date,
        IEnumerable<VetAvailability> availabilities,
        IEnumerable<(DateTime Start, DateTime End)> busy,
        int durationMinutes,
        DateTime now)
    {
        var day = date.Date;
        var duration = TimeSpan.FromMinutes(durationMinutes);
        var step = TimeSpan.FromMinutes(StepMinutes);
        var busyList = busy.ToList();
        var result = new List<DateTime>();

        // Hekimin yalnızca o günün haftalık aralıkları (ör. Salı 09:00-12:00 ve 13:00-17:00)
        foreach (var window in availabilities.Where(a => a.DayOfWeek == day.DayOfWeek))
        {
            var windowEnd = day + window.EndTime.ToTimeSpan();

            // Hizmetin tamamı çalışma aralığına sığmalı: 16:45'te başlayan 30 dk'lık muayene 17:00'de biten aralığa sığmaz
            for (var start = day + window.StartTime.ToTimeSpan(); start + duration <= windowEnd; start += step)
            {
                if (start <= now) continue; // geçmiş saat seçilemez

                var end = start + duration;

                // İki aralık, biri diğeri bitmeden başlıyorsa çakışır
                if (busyList.Any(b => b.Start < end && start < b.End)) continue;

                result.Add(start);
            }
        }

        return result.Distinct().OrderBy(s => s).ToList();
    }
}
