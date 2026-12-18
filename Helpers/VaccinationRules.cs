using Microsoft.AspNetCore.Mvc.ModelBinding;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Helpers;

// Aşı kaydının tarih kuralları. Hem üye/admin (PetsController) hem hekim (VetPanelController)
// aşı ekleyebildiği için kurallar tek yerde durur.
public static class VaccinationRules
{
    // prefix: formdaki alan öneki (ekleme formunda "NewVaccination", düzenleme formunda "Input")
    public static void Validate(ModelStateDictionary modelState, VaccinationInput input, Pet pet,
        string prefix = "NewVaccination")
    {
        if (input.DateGiven.Date > DateTime.Today)
            modelState.AddModelError($"{prefix}.DateGiven", "Yapıldığı tarih ileri bir tarih olamaz.");
        else if (input.DateGiven.Date < pet.BirthDate.Date)
            modelState.AddModelError($"{prefix}.DateGiven", "Aşı tarihi hayvanın doğum tarihinden önce olamaz.");

        if (input.NextDueDate is { } next && next.Date <= input.DateGiven.Date)
            modelState.AddModelError($"{prefix}.NextDueDate", "Sonraki doz tarihi, yapıldığı tarihten sonra olmalıdır.");
    }
}
