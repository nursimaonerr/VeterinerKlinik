using System.Globalization;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Helpers;

public enum VaccineDueState
{
    NoNextDose,  // tekrar dozu yok
    UpToDate,    // sonraki doza 30 günden fazla var
    DueSoon,     // sonraki doz 30 gün içinde
    Overdue,     // sonraki doz tarihi geçti
    Renewed      // aynı aşının daha yeni bir dozu yapılmış; bu kaydın tarihi artık geçersiz
}

// Aşı takvimi hesapları. Her aşı için yalnızca en son yapılan doz dikkate alınır:
// örneğin geçen yılki kuduz aşısının "sonraki doz" tarihi, bu yılki doz yapıldıysa önemsizdir.
public static class VaccineSchedule
{
    public const int DueSoonDays = 30;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    // Aşı adına göre (büyük/küçük harf ve baş/son boşluk farkı gözetmeden) en son dozlar
    public static List<Vaccination> LatestDoses(IEnumerable<Vaccination> vaccinations) =>
        vaccinations
            .GroupBy(v => v.VaccineName.Trim().ToLower(Tr))
            .Select(g => g.OrderByDescending(v => v.DateGiven).ThenByDescending(v => v.Id).First())
            .ToList();

    public static VaccineDueState StateOf(Vaccination v, ISet<int> latestDoseIds)
    {
        if (!latestDoseIds.Contains(v.Id)) return VaccineDueState.Renewed;
        if (v.NextDueDate is not { } next) return VaccineDueState.NoNextDose;
        if (next.Date < DateTime.Today) return VaccineDueState.Overdue;
        if (next.Date <= DateTime.Today.AddDays(DueSoonDays)) return VaccineDueState.DueSoon;
        return VaccineDueState.UpToDate;
    }

    // Liste sayfalarındaki uyarı rozetleri için: kaç aşı gecikmiş, kaçı yaklaşıyor
    public static (int Overdue, int DueSoon) Summary(IEnumerable<Vaccination> vaccinations)
    {
        var latest = LatestDoses(vaccinations);
        var ids = latest.Select(v => v.Id).ToHashSet();
        var states = latest.Select(v => StateOf(v, ids)).ToList();
        return (states.Count(s => s == VaccineDueState.Overdue), states.Count(s => s == VaccineDueState.DueSoon));
    }

    public static (string Css, string Text) Badge(VaccineDueState state) => state switch
    {
        VaccineDueState.Overdue => ("bg-danger", "Gecikti"),
        VaccineDueState.DueSoon => ("bg-warning text-dark", "Yaklaşıyor"),
        VaccineDueState.UpToDate => ("bg-success", "Güncel"),
        VaccineDueState.Renewed => ("bg-secondary", "Yenilendi"),
        _ => ("bg-light text-dark border", "Tekrar yok")
    };
}
