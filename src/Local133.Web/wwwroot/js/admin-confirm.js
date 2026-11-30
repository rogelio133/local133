// Modal de confirmación compartido (lista de espera del admin, 7.1). El botón que lo abre (data-bs-toggle="modal")
// trae la acción del formulario y los textos: un solo modal por página en lugar de uno por fila y acción.
(function () {
    'use strict';

    document.querySelectorAll('[data-confirm-modal]').forEach(function (modal) {
        modal.addEventListener('show.bs.modal', function (event) {
            var trigger = event.relatedTarget;
            if (!trigger) {
                return;
            }

            modal.querySelector('form').setAttribute('action', trigger.getAttribute('data-confirm-action'));
            modal.querySelector('[data-confirm-title]').textContent = trigger.getAttribute('data-confirm-title');
            modal.querySelector('[data-confirm-message]').textContent = trigger.getAttribute('data-confirm-message');
            var submit = modal.querySelector('[data-confirm-submit]');
            submit.textContent = trigger.getAttribute('data-confirm-submit-text');
            submit.className = 'btn ' + (trigger.getAttribute('data-confirm-submit-class') || 'btn-primary');
        });
    });
})();
