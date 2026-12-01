using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinik.Models.Entities;

public class Pet
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Hayvan adı zorunludur."), StringLength(50)]
    [Display(Name = "Adı")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tür zorunludur."), StringLength(50)]
    [Display(Name = "Tür")]
    public string Species { get; set; } = string.Empty;

    [StringLength(50)]
    [Display(Name = "Irk")]
    public string? Breed { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Doğum Tarihi")]
    public DateTime BirthDate { get; set; } = DateTime.Today;

    [Range(0.05, 500, ErrorMessage = "Kilo 0,05 ile 500 kg arasında olmalıdır.")]
    [Display(Name = "Kilo (kg)")]
    public double WeightKg { get; set; }

    [Display(Name = "Fotoğraf")]
    public string? PhotoPath { get; set; }

    public string OwnerId { get; set; } = string.Empty;
    public ApplicationUser? Owner { get; set; }

    public ICollection<Vaccination> Vaccinations { get; set; } = new List<Vaccination>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
