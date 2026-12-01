using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinik.Models.Entities;

public class Veterinarian
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ad soyad zorunludur."), StringLength(100)]
    [Display(Name = "Ad Soyad")]
    public string FullName { get; set; } = string.Empty;

    // Uzmanlık alanları virgülle ayrılır: Küçük hayvan, Cerrahi
    [StringLength(200)]
    [Display(Name = "Uzmanlık Alanları")]
    public string? Specialties { get; set; }

    [Display(Name = "Klinik")]
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }

    // Veterinerin giriş yapabilmesi için Identity kullanıcısı ile ilişki
    public string? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public ICollection<VeterinarianService> VeterinarianServices { get; set; } = new List<VeterinarianService>();
    public ICollection<VetAvailability> Availabilities { get; set; } = new List<VetAvailability>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
