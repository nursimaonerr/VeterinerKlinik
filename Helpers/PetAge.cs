namespace VeterinerKlinik.Helpers;

// Doğum tarihinden okunabilir yaş metni üretir: "5 aylık", "2 yaşında", "2 yaş 3 aylık"
public static class PetAge
{
    public static string Describe(DateTime birthDate)
    {
        var today = DateTime.Today;
        int months = (today.Year - birthDate.Year) * 12 + today.Month - birthDate.Month;
        if (today.Day < birthDate.Day) months--; // ay günü henüz dolmadıysa tam ay sayılmaz

        if (months < 1) return "1 aylıktan küçük";
        if (months < 12) return $"{months} aylık";

        int years = months / 12, rest = months % 12;
        return rest == 0 ? $"{years} yaşında" : $"{years} yaş {rest} aylık";
    }
}
