// Chips de filtros (nav.filter-chips[data-filter-chips]: estatus de la lista de espera, estatus de Ventas y categorías
// de productos; ajustes 2026-11-30). Una fila con scroll horizontal propio:
// - .has-more mientras quedan chips a la derecha: el SCSS difumina el borde derecho para que se note que hay más;
//   al llegar al final se quita.
// - Al cargar, el chip activo se centra en su fila si quedó fuera (solo en horizontal: scrollIntoView movería la página).
// Los chips que llegan en un fragmento (product-search.js) se preparan con window.Local133FilterChips.init(contenedor).
// Sin JS la fila se desliza igual, solo sin el difuminado.
(function () {
    'use strict';

    var SELECTOR = '[data-filter-chips]';

    function update(row) {
        var more = row.scrollLeft + row.clientWidth < row.scrollWidth - 2;
        row.classList.toggle('has-more', more);
    }

    function revealActive(row) {
        var active = row.querySelector('.is-active');
        if (!active) {
            return;
        }
        var left = active.offsetLeft - row.offsetLeft;
        if (left < row.scrollLeft || left + active.offsetWidth > row.scrollLeft + row.clientWidth) {
            row.scrollLeft = left - (row.clientWidth - active.offsetWidth) / 2;
        }
    }

    function init(root) {
        var scope = root || document;
        var rows = scope.matches && scope.matches(SELECTOR) ? [scope] : scope.querySelectorAll(SELECTOR);
        Array.prototype.forEach.call(rows, function (row) {
            revealActive(row);
            update(row);
        });
    }

    // El scroll no burbujea: se escucha en captura, así sirve también para las filas que se reemplazan después.
    document.addEventListener('scroll', function (event) {
        var row = event.target;
        if (row instanceof Element && row.matches(SELECTOR)) {
            update(row);
        }
    }, { capture: true, passive: true });

    var frame = 0;
    window.addEventListener('resize', function () {
        cancelAnimationFrame(frame);
        frame = requestAnimationFrame(function () {
            Array.prototype.forEach.call(document.querySelectorAll(SELECTOR), update);
        });
    });

    window.Local133FilterChips = { init: init };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { init(); });
    } else {
        init();
    }
    // Las fuentes web cambian el ancho de los chips después de cargar.
    if (document.fonts && document.fonts.ready) {
        document.fonts.ready.then(function () {
            Array.prototype.forEach.call(document.querySelectorAll(SELECTOR), update);
        });
    }
})();
