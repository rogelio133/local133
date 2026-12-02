// «Vendedores adicionales» (/app/vendedores, 8.4): cada modal (cambiar nombre, desactivar y revocar) es uno solo para
// toda la lista; al abrirlo se le pone la acción del renglón ([data-action] del botón) y el nombre ([data-name]).
(function () {
    'use strict';

    function nameOf(button) {
        var row = button && button.closest('[data-name]');
        return row ? row.getAttribute('data-name') : '';
    }

    function wire(modalId, formSelector, onShow) {
        var modal = document.getElementById(modalId);
        if (!modal) {
            return;
        }
        var form = modal.querySelector(formSelector);
        modal.addEventListener('show.bs.modal', function (event) {
            var button = event.relatedTarget;
            if (!button || !form) {
                return;
            }
            form.action = button.getAttribute('data-action');
            var name = nameOf(button);
            modal.querySelectorAll('[data-seller-modal-name]').forEach(function (span) { span.textContent = name; });
            if (onShow) {
                onShow(form, name);
            }
        });
        return modal;
    }

    var rename = wire('rename-seller', '[data-seller-rename-form]', function (form, name) {
        var input = form.querySelector('[data-seller-rename-input]');
        if (input) {
            input.value = name;
        }
        // Errores de una apertura anterior.
        if (window.jQuery && window.jQuery(form).data('validator')) {
            window.jQuery(form).validate().resetForm();
        }
    });
    if (rename) {
        rename.addEventListener('shown.bs.modal', function () {
            var input = rename.querySelector('[data-seller-rename-input]');
            if (input) {
                input.focus();
                input.select();
            }
        });
    }

    wire('deactivate-seller', '[data-seller-deactivate-form]');
    wire('revoke-seller-invitation', '[data-seller-revoke-form]');
})();
