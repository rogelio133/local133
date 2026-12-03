// Notificaciones push (9.1). Se carga en las pantallas del vendedor (_PushSync en _MerchantLayout) y, desde la 9.3, del admin.
// 1. Resincroniza: si este navegador ya dio permiso y tiene suscripción, pero el servidor no la tiene para esta sesión
//    (P1: al cerrar sesión o entrar en otro dispositivo se borran), la vuelve a mandar. Se recuerda en localStorage con
//    la huella de la sesión para no repetir el POST en cada página.
// 2. Pantalla «Notificaciones» ([data-push-page]): muestra el estado de este dispositivo ([data-push-state]) y los
//    botones Activar, Desactivar y Enviar aviso de prueba. El permiso solo se pide con el toque del usuario.
// 3. Tarjeta de la venta pagada ([data-push-offer], P3 de la 9.2): «¿Te avisamos cuando te paguen?». Solo se muestra si
//    este dispositivo puede recibirlas, el permiso no se ha pedido, no hay suscripción y no se descartó antes; al
//    aceptar, negar o tocar «Ahora no» ya no se vuelve a ofrecer en la venta (localStorage).
// Las llamadas van a /api/push con la cookie y el token antiforgery en el encabezado RequestVerificationToken.
(function () {
    'use strict';

    var STORE_KEY = 'l133-push';
    var OFFER_KEY = 'l133-push-offer';
    var sync = document.querySelector('[data-push-sync]');
    var page = document.querySelector('[data-push-page]');
    var offer = document.querySelector('[data-push-offer]');
    if (!sync && !page && !offer) {
        return;
    }

    var tokenInput = sync ? sync.querySelector('input[name="__RequestVerificationToken"]') : null;
    var token = tokenInput ? tokenInput.value : '';
    var session = sync ? sync.getAttribute('data-push-session') || '' : '';
    var supported = 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
    var standalone = window.matchMedia('(display-mode: standalone)').matches || window.navigator.standalone === true;
    var isIos = /iphone|ipad|ipod/i.test(navigator.userAgent) ||
        (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);

    function notify(kind, message) {
        if (window.local133 && window.local133.notify) {
            window.local133.notify(kind, message);
        }
    }

    function remember(endpoint) {
        try { window.localStorage.setItem(STORE_KEY, session + '|' + endpoint); } catch (e) { /* modo privado */ }
    }

    function remembered(endpoint) {
        try { return window.localStorage.getItem(STORE_KEY) === session + '|' + endpoint; } catch (e) { return false; }
    }

    function forget() {
        try { window.localStorage.removeItem(STORE_KEY); } catch (e) { /* modo privado */ }
    }

    function api(method, url, body) {
        var options = {
            method: method,
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { 'RequestVerificationToken': token }
        };
        if (body) {
            options.headers['Content-Type'] = 'application/json';
            options.body = JSON.stringify(body);
        }
        return fetch(url, options);
    }

    function registration() {
        return navigator.serviceWorker.register('/sw.js').then(function () {
            return navigator.serviceWorker.ready;
        });
    }

    function currentSubscription() {
        return registration().then(function (reg) { return reg.pushManager.getSubscription(); });
    }

    // Manda la suscripción al servidor; regresa la etiqueta del dispositivo.
    function save(subscription) {
        return api('POST', '/api/push/suscripciones', subscription.toJSON()).then(function (response) {
            if (!response.ok) {
                throw new Error('POST suscripciones: ' + response.status);
            }
            remember(subscription.endpoint);
            return response.json();
        }).then(function (data) { return data && data.deviceLabel; });
    }

    // Clave VAPID pública (base64url) → bytes para applicationServerKey.
    function keyBytes(base64Url) {
        var padding = '='.repeat((4 - base64Url.length % 4) % 4);
        var raw = window.atob((base64Url + padding).replace(/-/g, '+').replace(/_/g, '/'));
        var bytes = new Uint8Array(raw.length);
        for (var i = 0; i < raw.length; i++) {
            bytes[i] = raw.charCodeAt(i);
        }
        return bytes;
    }

    // 1. Resincronizar (todas las pantallas). Sin permiso o sin suscripción no hace nada.
    function resync() {
        if (!sync || !supported || Notification.permission !== 'granted') {
            return Promise.resolve(null);
        }
        return currentSubscription().then(function (subscription) {
            if (!subscription) {
                forget();
                return null;
            }
            if (remembered(subscription.endpoint)) {
                return subscription;
            }
            return save(subscription).then(function () { return subscription; });
        });
    }

    var synced = resync().catch(function (error) {
        console.warn('No se pudo sincronizar la suscripción push.', error);
        return null;
    });

    var busy = false;

    function showState(name) {
        if (!page) {
            return;
        }
        var states = page.querySelectorAll('[data-push-state]');
        for (var i = 0; i < states.length; i++) {
            states[i].hidden = states[i].getAttribute('data-push-state') !== name;
        }
    }

    function setDevice(label) {
        var device = page ? page.querySelector('[data-push-device]') : null;
        if (device && label) {
            device.textContent = label;
        }
    }

    function refresh() {
        if (page.getAttribute('data-push-available') !== 'true') {
            showState('unavailable');
            return Promise.resolve();
        }
        if (isIos && !standalone) {
            showState('ios-install');
            return Promise.resolve();
        }
        if (!supported || !sync) {
            showState('unsupported');
            return Promise.resolve();
        }
        if (Notification.permission === 'denied') {
            showState('denied');
            return Promise.resolve();
        }
        return synced.then(function (subscription) {
            showState(subscription && Notification.permission === 'granted' ? 'on' : 'off');
        });
    }

    function withBusy(button, action) {
        if (busy) {
            return;
        }
        busy = true;
        button.disabled = true;
        action().catch(function (error) {
            console.warn('Notificaciones push:', error);
            notify('error', 'No pudimos completar la acción. Inténtalo de nuevo.');
        }).then(function () {
            busy = false;
            button.disabled = false;
        });
    }

    function enable() {
        // requestPermission va primero y directo en el toque (Safari lo exige).
        return Notification.requestPermission().then(function (permission) {
            if (permission === 'denied') {
                showState('denied');
                return null;
            }
            if (permission !== 'granted') {
                return null;
            }
            return fetch('/api/push/clave-publica', { credentials: 'same-origin', cache: 'no-store' })
                .then(function (response) {
                    if (!response.ok) {
                        throw new Error('GET clave-publica: ' + response.status);
                    }
                    return response.json();
                })
                .then(function (data) {
                    return registration().then(function (reg) {
                        // Si ya había una suscripción (p. ej. con otras llaves), se cambia por una nueva.
                        return reg.pushManager.getSubscription().then(function (old) {
                            return old ? old.unsubscribe() : true;
                        }).then(function () {
                            return reg.pushManager.subscribe({
                                userVisibleOnly: true,
                                applicationServerKey: keyBytes(data.publicKey)
                            });
                        });
                    });
                })
                .then(save)
                .then(function (label) {
                    setDevice(label);
                    showState('on');
                    notify('success', 'Listo: activamos las notificaciones en este dispositivo.');
                });
        });
    }

    function disable() {
        return currentSubscription().then(function (subscription) {
            if (!subscription) {
                return null;
            }
            return api('DELETE', '/api/push/suscripciones', { endpoint: subscription.endpoint }).then(function (response) {
                if (!response.ok) {
                    throw new Error('DELETE suscripciones: ' + response.status);
                }
                return subscription.unsubscribe();
            });
        }).then(function () {
            forget();
            showState('off');
            notify('success', 'Desactivamos las notificaciones en este dispositivo.');
        });
    }

    function sendTest(retry) {
        return currentSubscription().then(function (subscription) {
            if (!subscription) {
                showState('off');
                return null;
            }
            return api('POST', '/api/push/prueba', { endpoint: subscription.endpoint }).then(function (response) {
                if (response.status === 404 && retry) {
                    // El servidor no la tenía para esta sesión: se registra y se intenta una vez más.
                    forget();
                    return save(subscription).then(function () { return sendTest(false); });
                }
                if (response.status === 429) {
                    notify('warning', 'Espera un momento antes de mandar otro aviso de prueba.');
                    return null;
                }
                if (!response.ok) {
                    throw new Error('POST prueba: ' + response.status);
                }
                notify('success', 'Te mandamos un aviso de prueba. Si no llega en un minuto, revisa que las notificaciones no estén silenciadas.');
                return null;
            });
        });
    }

    // 3. Tarjeta de la venta pagada (P3).
    function offerDismissed() {
        try { return window.localStorage.getItem(OFFER_KEY) === 'done'; } catch (e) { return false; }
    }

    function closeOffer() {
        try { window.localStorage.setItem(OFFER_KEY, 'done'); } catch (e) { /* modo privado */ }
        offer.hidden = true;
    }

    if (offer) {
        // Sin sync no hay llaves ni sesión; en iPhone sin instalar no se puede pedir el permiso.
        if (sync && supported && !(isIos && !standalone) && Notification.permission === 'default' && !offerDismissed()) {
            synced.then(function (subscription) {
                offer.hidden = !!subscription;
            });
        }

        offer.addEventListener('click', function (event) {
            var button = event.target.closest('[data-push-offer-enable], [data-push-offer-dismiss]');
            if (!button) {
                return;
            }
            if (button.hasAttribute('data-push-offer-dismiss')) {
                closeOffer();
                return;
            }
            withBusy(button, function () {
                return enable().then(function () {
                    // Concedido, negado o cerrado sin responder: no se vuelve a ofrecer aquí (sigue en «Notificaciones»).
                    closeOffer();
                });
            });
        });
    }

    if (!page) {
        return;
    }

    // 2. Pantalla «Notificaciones».
    page.addEventListener('click', function (event) {
        var button = event.target.closest('[data-push-enable], [data-push-disable], [data-push-test]');
        if (!button) {
            return;
        }
        if (button.hasAttribute('data-push-enable')) {
            withBusy(button, enable);
        } else if (button.hasAttribute('data-push-disable')) {
            withBusy(button, disable);
        } else {
            withBusy(button, function () { return sendTest(true); });
        }
    });

    refresh().catch(function (error) {
        console.warn('No se pudo revisar el estado de las notificaciones.', error);
        showState('off');
    });
})();
