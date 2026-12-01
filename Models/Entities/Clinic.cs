using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinik.Models.Entities;

public class Clinic
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Klinik adı zorunludur."), StringLength(100)]
    [Display(Name = "Klinik Adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Adres zorunludur."), StringLength(250)]
    [Display(Name = "Adres")]
    public string Address { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Geçerli bir telefon giriniz."), StringLength(20)]
    [Display(Name = "Telefon")]
    public string? Phone { get; set; }

    [Display(Name = "Açılış Saati")]
    public TimeOnly OpenTime { get; set; } = new(9, 0);

    [Display(Name = "Kapanış Saati")]
    public TimeOnly CloseTime { get; set; } = new(18, 0);

    public ICollection<Service> Services { get; set; } = new List<Service>();
    public ICollection<Veterinarian> Veterinarians { get; set; } = new List<Veterinarian>();
}
