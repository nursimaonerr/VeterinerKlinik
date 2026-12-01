using System.ComponentModel.DataAnnotations;

namespace VeterinerKlinik.Models.Entities;

public class Vaccination
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Aşı adı zorunludur."), StringLength(100)]
    [Display(Name = "Aşı Adı")]
    public string VaccineName { get; set; } = string.Empty;

    [DataType(DataType.Date)]
    [Display(Name = "Yapıldığı Tarih")]
    public DateTime DateGiven { get; set; } = DateTime.Today;

    [DataType(DataType.Date)]
    [Display(Name = "Sonraki Doz Tarihi")]
    public DateTime? NextDueDate { get; set; }

    [Display(Name = "Evcil Hayvan")]
    public int PetId { get; set; }
    public Pet? Pet { get; set; }
}
