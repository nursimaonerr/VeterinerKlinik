using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Helpers;

// Randevu durumlarının ekranda görünen Türkçe adı ve rozet rengi
public static class AppointmentDisplay
{
    public static (string Css, string Text) Badge(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Bekliyor => ("bg-warning text-dark", "Onay Bekliyor"),
        AppointmentStatus.Onaylandi => ("bg-success", "Onaylandı"),
        AppointmentStatus.Reddedildi => ("bg-danger", "Reddedildi"),
        AppointmentStatus.Tamamlandi => ("bg-secondary", "Tamamlandı"),
        AppointmentStatus.Iptal => ("bg-dark", "İptal Edildi"),
        _ => ("bg-light text-dark", status.ToString())
    };

    // Saati dolu sayan ve iptal edilebilen "canlı" randevu durumları
    public static bool IsActive(AppointmentStatus status) =>
        status is AppointmentStatus.Bekliyor or AppointmentStatus.Onaylandi;
}
