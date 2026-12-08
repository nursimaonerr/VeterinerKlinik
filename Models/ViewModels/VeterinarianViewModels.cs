using System.ComponentModel.DataAnnotations;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Models.ViewModels;

// Hekim ekleme/düzenleme formu.
// Entity yerine ViewModel kullanılır çünkü formda tabloda olmayan alanlar var
// (giriş e-postası, şifre, seçilen hizmetler).
public class VeterinarianFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Ad soyad zorunludur."), StringLength(100)]
    [Display(Name = "Ad Soyad")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(200)]
    [Display(Name = "Uzmanlık Alanları")]
    public string? Specialties { get; set; }

    [Display(Name = "Klinik")]
    public int ClinicId { get; set; }

    [Display(Name = "Verdiği Hizmetler")]
    public List<int> SelectedServiceIds { get; set; } = new();

    // Giriş hesabı bilgileri: yalnızca yeni hekim eklenirken zorunlu (kontrol controller'da)
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta giriniz.")]
    [Display(Name = "Giriş E-postası")]
    public string? Email { get; set; }

    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Şifre en az 3 karakter olmalıdır.")]
    [Display(Name = "Şifre")]
    public string? Password { get; set; }

    public bool IsNew => Id == 0;
}

// Çalışma saati ekleme formu: seçilen her güne aynı saat aralığı eklenir
public class AvailabilityInput
{
    [Display(Name = "Günler")]
    public List<DayOfWeek> Days { get; set; } = new();

    [Display(Name = "Başlangıç")]
    public TimeOnly StartTime { get; set; } = new(9, 0);

    [Display(Name = "Bitiş")]
    public TimeOnly EndTime { get; set; } = new(17, 0);
}

// Çalışma saatleri sayfası: hekim bilgisi + yeni aralık formu
public class ScheduleViewModel
{
    public Veterinarian Veterinarian { get; set; } = null!;
    public AvailabilityInput NewSlot { get; set; } = new();
}
