// Caché de esta pestaña. Pinta lo último guardado y después pide la API.
// Si la API no llega, queda lo guardado: es mejor que una página en blanco, y no es la verdad.
// La verdad sigue siendo /api/v1/jobs, que a su vez puede salir de Redis o de SQL.
(function () {
    var box = document.getElementById("results");
    var note = document.getElementById("cache-note");
    var form = document.getElementById("board-search");
    if (!box || !form) return;

    var params = new URLSearchParams(window.location.search);
    var query = params.get("q") || "";
    var page = params.get("page") || "1";
    var key = "hiring:board:" + query + ":" + page;
    var cached = sessionStorage.getItem(key);
    if (cached) {
        box.innerHTML = cached;
        note.hidden = false;
        note.textContent = "Mostrando la última búsqueda de esta pestaña mientras llega la respuesta.";
    }

    fetch("/api/v1/jobs?q=" + encodeURIComponent(query) + "&page=" + encodeURIComponent(page))
        .then(function (response) { return response.json(); })
        .then(function (payload) {
            var items = payload.items || [];
            if (items.length === 0) {
                box.innerHTML = "<p>No hay búsquedas publicadas para esa búsqueda.</p>";
            } else {
                var html = '<div class="job-grid">';
                items.forEach(function (job) {
                    html += '<article class="card"><p class="chip">' + escapeHtml(job.area) + '</p>';
                    html += '<h2><a href="/Jobs/Details/' + job.id + '">' + escapeHtml(job.title) + '</a></h2>';
                    html += '<p class="meta">' + job.openings + " puesto(s)</p></article>";
                });
                html += "</div>";
                box.innerHTML = html;
            }
            sessionStorage.setItem(key, box.innerHTML);
            note.hidden = true;
        })
        .catch(function () {
            if (!cached) box.innerHTML = "<p>No se pudo actualizar el listado.</p>";
        });

    function escapeHtml(value) {
        return String(value).replace(/[&<>"']/g, function (character) {
            return ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[character];
        });
    }
})();
