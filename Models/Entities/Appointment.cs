using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinik.Models.Entities;

public enum AppointmentStatus
{
    Bekliyor = 0,
    Onaylandi = 1,
    Reddedildi = 2,
    Tamamlandi = 3,
    Iptal = 4
}

public class Appointment
{
    public int Id { get; set; }

    [Display(Name = "Evcil Hayvan")]
    public int PetId { get; set; }
    public Pet? Pet { get; set; }

    [Display(Name = "Hizmet")]
    public int ServiceId { get; set; }
    public Service? Service { get; set; }

    [Display(Name = "Veteriner")]
    public int VeterinarianId { get; set; }
    public Veterinarian? Veterinarian { get; set; }

    [Display(Name = "Başlangıç")]
    public DateTime StartTime { get; set; }

    [Display(Name = "Bitiş")]
    public DateTime EndTime { get; set; }

    // Randevu anındaki süre ve ücret saklanır (hizmet sonradan değişse de kayıt bozulmasın)
    [Display(Name = "Süre (dk)")]
    public int DurationMinutes { get; set; }

    [Display(Name = "Ücret (TL)")]
    public decimal Price { get; set; }

    [Display(Name = "Durum")]
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Bekliyor;

    [StringLength(1000)]
    [Display(Name = "Muayene Notu")]
    public string? ExaminationNote { get; set; }

    [StringLength(300)]
    [Display(Name = "Red / İptal Nedeni")]
    public string? StatusReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
