// Hekim formu: yalnızca seçilen kliniğe ait hizmetleri göster.
// Başka kliniğin hizmeti gizlenirken işareti de kaldırılır (sunucu da ayrıca kontrol eder).
(function () {
    var clinicSelect = document.getElementById('ClinicId');
    var emptyMessage = document.getElementById('noServices');
    if (!clinicSelect) return;

    function filterServices() {
        var clinicId = clinicSelect.value;
        var visibleCount = 0;

        document.querySelectorAll('.service-item').forEach(function (item) {
            var belongs = item.dataset.clinic === clinicId;
            item.classList.toggle('d-none', !belongs);
            if (belongs) visibleCount++;
            else item.querySelector('input').checked = false;
        });

        emptyMessage.classList.toggle('d-none', visibleCount > 0);
    }

    clinicSelect.addEventListener('change', filterServices);
    filterServices(); // sayfa ilk açıldığında da uygula
})();
