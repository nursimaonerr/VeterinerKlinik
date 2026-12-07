namespace VeterinerKlinik.Models.ViewModels;

// Admin panelindeki özet kartlarda gösterilen sayılar
public class AdminDashboardViewModel
{
    public int ClinicCount { get; set; }
    public int ServiceCount { get; set; }
    public int VeterinarianCount { get; set; }
    public int PetCount { get; set; }
    public int PendingAppointmentCount { get; set; }
}
