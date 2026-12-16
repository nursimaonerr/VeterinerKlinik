using Microsoft.AspNetCore.Mvc.ModelBinding;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Helpers;

// Aşı kaydının tarih kuralları. Hem üye/admin (PetsController) hem hekim (VetPanelController)
// aşı ekleyebildiği için kurallar tek yerde durur.
public static class VaccinationRules
{
    public static void Validate(ModelStateDictionary modelState, VaccinationInput input, Pet pet)
    {
        if (input.DateGiven.Date > DateTime.Today)
            modelState.AddModelError("NewVaccination.DateGiven", "Yapıldığı tarih ileri bir tarih olamaz.");
        else if (input.DateGiven.Date < pet.BirthDate.Date)
            modelState.AddModelError("NewVaccination.DateGiven", "Aşı tarihi hayvanın doğum tarihinden önce olamaz.");

        if (input.NextDueDate is { } next && next.Date <= input.DateGiven.Date)
            modelState.AddModelError("NewVaccination.NextDueDate", "Sonraki doz tarihi, yapıldığı tarihten sonra olmalıdır.");
    }
}
