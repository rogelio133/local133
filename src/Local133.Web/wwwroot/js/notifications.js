// Avisos tipo toast (Bootstrap). Los que manda el servidor (TempData.NotifySuccess/NotifyError/…, parcial
// Views/Shared/_Notifications) se muestran al cargar; desde JS: window.local133.notify('success', 'Listo').
// Success e info se borran solos a los 5 s; warning y error se quedan hasta cerrarlos (igual que Notification.cs).
(function () {
    'use strict';

    var DELAY_MS = 5000;
    var KINDS = {
        success: { css: 'text-bg-success', icon: 'bi-check-circle-fill', autohide: true, dark: true },
        info: { css: 'text-bg-info', icon: 'bi-info-circle-fill', autohide: true, dark: false },
        warning: { css: 'text-bg-warning', icon: 'bi-exclamation-triangle-fill', autohide: false, dark: false },
        error: { css: 'text-bg-danger', icon: 'bi-x-octagon-fill', autohide: false, dark: true }
    };

    var container = document.querySelector('[data-notifications]');
    if (!container || !window.bootstrap || !window.bootstrap.Toast) {
        return;
    }

    function show(toast) {
        toast.addEventListener('hidden.bs.toast', function () {
            toast.remove();
        });
        window.bootstrap.Toast.getOrCreateInstance(toast).show();
    }

    // options: { autohide: bool, delay: ms } para cambiar lo que trae el tipo.
    function notify(kind, message, options) {
        var config = KINDS[kind] || KINDS.info;
        var autohide = options && typeof options.autohide === 'boolean' ? options.autohide : config.autohide;
        var delay = options && options.delay > 0 ? options.delay : DELAY_MS;

        var toast = document.createElement('div');
        toast.className = 'toast border-0 ' + config.css;
        toast.setAttribute('role', autohide ? 'status' : 'alert');
        toast.setAttribute('aria-live', autohide ? 'polite' : 'assertive');
        toast.setAttribute('aria-atomic', 'true');
        toast.setAttribute('data-bs-autohide', autohide ? 'true' : 'false');
        toast.setAttribute('data-bs-delay', String(delay));
        toast.setAttribute('data-notification', KINDS[kind] ? kind : 'info');

        var row = document.createElement('div');
        row.className = 'd-flex align-items-start';
        var body = document.createElement('div');
        body.className = 'toast-body d-flex gap-2 text-break';
        var icon = document.createElement('i');
        icon.className = 'bi ' + config.icon;
        icon.setAttribute('aria-hidden', 'true');
        var text = document.createElement('span');
        text.textContent = message;
        body.appendChild(icon);
        body.appendChild(text);
        var close = document.createElement('button');
        close.type = 'button';
        close.className = 'btn-close ' + (config.dark ? 'btn-close-white ' : '') + 'me-2 mt-2 flex-shrink-0';
        close.setAttribute('data-bs-dismiss', 'toast');
        close.setAttribute('aria-label', 'Cerrar');
        row.appendChild(body);
        row.appendChild(close);
        toast.appendChild(row);

        container.appendChild(toast);
        show(toast);
        return toast;
    }

    container.querySelectorAll('.toast').forEach(show);

    window.local133 = window.local133 || {};
    window.local133.notify = notify;
})();
