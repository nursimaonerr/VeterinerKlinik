using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Models.ViewModels;

// Veteriner paneli ana sayfası: randevular yapılacak işe göre gruplanır
public class VetDashboardViewModel
{
    public Veterinarian Veterinarian { get; set; } = null!;
    public List<Appointment> Pending { get; set; } = new();   // onay bekleyenler
    public List<Appointment> Due { get; set; } = new();       // günü gelmiş, muayene edilecek
    public List<Appointment> Upcoming { get; set; } = new();  // ileri tarihli onaylılar
    public List<Appointment> History { get; set; } = new();   // tamamlanan, reddedilen, iptal
}

// Muayene sayfası: randevu + hastanın geçmişi + aşı ekleme formu
public class VetExamViewModel
{
    public Appointment Appointment { get; set; } = null!;
    public List<Appointment> PastExams { get; set; } = new();
    public VaccinationInput NewVaccination { get; set; } = new();
}
