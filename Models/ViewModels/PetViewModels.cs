using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Models.ViewModels;

// Evcil hayvan ekleme/düzenleme formu.
// Entity yerine ViewModel kullanılır: sahip (OwnerId) formdan alınmaz, giriş yapan
// kullanıcıdan atanır; ayrıca fotoğraf dosyası alanı tabloda yoktur.
public class PetFormViewModel : IValidatableObject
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

    [Required(ErrorMessage = "Kilo zorunludur.")]
    [Range(0.05, 500, ErrorMessage = "Kilo 0,05 ile 500 kg arasında olmalıdır.")]
    [Display(Name = "Kilo (kg)")]
    public double? WeightKg { get; set; }

    [Display(Name = "Fotoğraf")]
    public IFormFile? Photo { get; set; }

    // Mevcut fotoğraf yalnızca gösterim için; sunucu veritabanından doldurur, formdan okunmaz
    [BindNever]
    public string? ExistingPhotoPath { get; set; }

    [Display(Name = "Mevcut fotoğrafı kaldır")]
    public bool RemovePhoto { get; set; }

    public bool IsNew => Id == 0;

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (BirthDate.Date > DateTime.Today)
            yield return new ValidationResult("Doğum tarihi ileri bir tarih olamaz.", new[] { nameof(BirthDate) });
        else if (BirthDate.Date < DateTime.Today.AddYears(-60))
            yield return new ValidationResult("Doğum tarihi en fazla 60 yıl önce olabilir.", new[] { nameof(BirthDate) });
    }
}

// Aşı ekleme formu (tarih kontrolleri hayvanın doğum tarihine bağlı olduğu için controller'da)
public class VaccinationInput
{
    [Required(ErrorMessage = "Aşı adı zorunludur."), StringLength(100)]
    [Display(Name = "Aşı Adı")]
    public string VaccineName { get; set; } = string.Empty;

    [DataType(DataType.Date)]
    [Display(Name = "Yapıldığı Tarih")]
    public DateTime DateGiven { get; set; } = DateTime.Today;

    [DataType(DataType.Date)]
    [Display(Name = "Sonraki Doz Tarihi")]
    public DateTime? NextDueDate { get; set; }
}

// Aşı kaydı düzenleme sayfası: hangi kayıt, hangi hayvan ve formdaki değerler
public class VaccinationEditViewModel
{
    public int VaccinationId { get; set; }
    public int PetId { get; set; }
    public string PetName { get; set; } = string.Empty;
    public VaccinationInput Input { get; set; } = new();
}

// Hayvan detay sayfası: hayvan bilgisi + aşı karnesi + yeni aşı formu
public class PetDetailsViewModel
{
    public Pet Pet { get; set; } = null!;
    public VaccinationInput NewVaccination { get; set; } = new();
}
