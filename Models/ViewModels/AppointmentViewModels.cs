using System.ComponentModel.DataAnnotations;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Models.ViewModels;

// Randevu alma sayfasındaki adım adım seçimler (adres çubuğundan gelir: /Appointments/Create?PetId=1&ServiceId=2...)
public class BookingQuery
{
    public int? PetId { get; set; }
    public int? ClinicId { get; set; }
    public int? ServiceId { get; set; }
    public int? VeterinarianId { get; set; }
    public DateTime? Date { get; set; }
}

// Randevu alma sayfasının gösterdiği veriler: her adımın seçenekleri ve en sonda boş saatler
public class BookingViewModel
{
    public BookingQuery Query { get; set; } = new();
    public List<Pet> Pets { get; set; } = new();
    public List<Clinic> Clinics { get; set; } = new();
    public List<Service> Services { get; set; } = new();
    public List<Veterinarian> Veterinarians { get; set; } = new();
    public Service? SelectedService { get; set; }
    public List<DateTime> Slots { get; set; } = new();
    public string? Message { get; set; }
    public DateTime MinDate { get; set; }
    public DateTime MaxDate { get; set; }
}

// Randevu saatini değiştirme sayfası: mevcut randevu + seçilen günün boş saatleri
public class AppointmentEditViewModel
{
    public Appointment Appointment { get; set; } = null!;
    public DateTime? Date { get; set; }
    public List<DateTime> Slots { get; set; } = new();
    public string? Message { get; set; }
    public DateTime MinDate { get; set; }
    public DateTime MaxDate { get; set; }
}

// Bir saate tıklanınca gönderilen bilgiler. Süre ve ücret formdan ALINMAZ:
// sunucu hizmetten kendisi okur, aksi halde kullanıcı fiyatı değiştirebilirdi.
public class BookingConfirmInput
{
    [Required] public int PetId { get; set; }
    [Required] public int ServiceId { get; set; }
    [Required] public int VeterinarianId { get; set; }
    [Required] public DateTime Start { get; set; }
}
