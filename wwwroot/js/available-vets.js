// Randevu Al sayfası: "tarihe göre müsait hekimler".
// Seçilen tarih için REST API'yi (GET /api/veterinarians/available) çağırır, dönen hekimleri ve
// boş saatleri listeler. Bir saate tıklanınca sayfadaki gizli randevu formu doldurulup gönderilir;
// kayıt ve tüm doğrulamalar yine sunucuda yapılır (bu betik yalnızca seçimi kolaylaştırır).
(function () {
    'use strict';

    var root = document.getElementById('available-vets');
    if (!root) return;

    var apiUrl = root.dataset.apiUrl;
    var serviceId = root.dataset.serviceId;
    var petId = root.dataset.petId;
    var dateInput = document.getElementById('available-date');
    var results = document.getElementById('available-results');
    var form = document.getElementById('quick-book');

    // Her isteğe sıra numarası verilir: kullanıcı tarihi hızlı değiştirirse geç gelen eski yanıt yenisini ezmesin
    var latestRequest = 0;

    function clear() {
        while (results.firstChild) results.removeChild(results.firstChild);
    }

    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) node.className = className;
        // API'den gelen metinler textContent ile yazılır (innerHTML değil): sayfaya HTML/script sızamaz
        if (text !== undefined) node.textContent = text;
        return node;
    }

    function showMessage(text, className) {
        clear();
        results.appendChild(el('p', className, text));
    }

    // "2026-12-22T10:00:00" -> "22.12.2026"  (tarayıcı saat dilimi dönüşümüne girmemek için metin olarak kesilir)
    function formatDate(iso) {
        return iso.substr(8, 2) + '.' + iso.substr(5, 2) + '.' + iso.substr(0, 4);
    }

    function formatTime(iso) {
        return iso.substr(11, 5);
    }

    function book(vet, slot) {
        var question = vet.fullName + ' ile ' + formatDate(slot) + ' ' + formatTime(slot) +
            ' için randevu talebi oluşturulsun mu?';
        if (!window.confirm(question)) return;

        form.elements['VeterinarianId'].value = vet.id;
        form.elements['Start'].value = slot.substr(0, 16); // "2026-12-22T10:00"
        form.submit();
    }

    function render(response) {
        if (!response.ok) {
            // Doğrulama hatalarında (400) sunucunun yazdığı Türkçe mesaj gösterilir
            var errors = response.body && response.body.errors;
            var first = errors && Object.keys(errors).length ? errors[Object.keys(errors)[0]][0] : null;
            var text = first || (response.status === 401
                ? 'Oturumunuz kapanmış, lütfen yeniden giriş yapın.'
                : 'Müsait hekimler alınamadı (hata ' + response.status + ').');
            showMessage(text, 'text-danger mb-0');
            return;
        }

        var vets = response.body || [];
        if (vets.length === 0) {
            showMessage('Bu tarihte bu hizmet için müsait hekim yok. Başka bir gün deneyin.', 'text-muted mb-0');
            return;
        }

        clear();
        vets.forEach(function (vet) {
            var box = el('div', 'border rounded p-3 mb-3');

            var title = el('div', 'fw-semibold', vet.fullName);
            if (vet.specialties) title.appendChild(el('small', 'text-muted ms-2', vet.specialties));
            box.appendChild(title);
            box.appendChild(el('div', 'small text-muted mb-2', vet.freeSlotCount + ' boş saat'));

            var buttons = el('div', 'd-flex flex-wrap gap-2');
            vet.slots.forEach(function (slot) {
                var button = el('button', 'btn btn-outline-success btn-sm', formatTime(slot));
                button.type = 'button';
                button.addEventListener('click', function () { book(vet, slot); });
                buttons.appendChild(button);
            });
            box.appendChild(buttons);

            results.appendChild(box);
        });
    }

    function load() {
        var date = dateInput.value;
        if (!date) { clear(); return; }

        var ticket = ++latestRequest;
        showMessage('Müsait hekimler aranıyor...', 'text-muted mb-0');

        var url = apiUrl +
            '?serviceId=' + encodeURIComponent(serviceId) +
            '&date=' + encodeURIComponent(date) +
            '&petId=' + encodeURIComponent(petId);

        fetch(url, { headers: { 'Accept': 'application/json' }, credentials: 'same-origin' })
            .then(function (r) {
                return r.json()
                    .catch(function () { return null; }) // 401/404 gibi gövdesiz yanıtlar
                    .then(function (body) { return { ok: r.ok, status: r.status, body: body }; });
            })
            .then(function (response) { if (ticket === latestRequest) render(response); })
            .catch(function () {
                if (ticket === latestRequest) showMessage('Sunucuya ulaşılamadı, lütfen tekrar deneyin.', 'text-danger mb-0');
            });
    }

    dateInput.addEventListener('change', load);
})();
