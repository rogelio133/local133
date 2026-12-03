// Ventana de bienvenida de Inicio (ajustes 2026-12-02): el servidor solo la pinta la primera vez; aquí se abre.
(function () {
    'use strict';
    var el = document.querySelector('[data-welcome-modal]');
    if (!el || !window.bootstrap) {
        return;
    }

    // Ya corre como app instalada (mismo criterio que pwa.js con la tarjeta «Instalar app»): el paso sobra.
    var standalone = window.matchMedia('(display-mode: standalone)').matches || window.navigator.standalone === true;
    var installStep = el.getAttribute('data-welcome-install-step');
    var install = installStep ? el.querySelector('[data-welcome-step="' + installStep + '"]') : null;
    if (standalone && install) {
        // d-flex lleva !important: el atributo hidden no bastaría.
        install.classList.replace('d-flex', 'd-none');
    }

    window.bootstrap.Modal.getOrCreateInstance(el).show();
})();
