// Service worker de Local133 (ajustes 2026-11-26, punto 12). Hace instalable el sitio y muestra offline.html cuando una
// navegación falla por falta de red. NO guarda datos: solo precarga la página sin conexión y su logo en el install, y nunca
// escribe en la caché lo que responde el sitio (/app, /admin, /api, /hubs, /Identity, /recibo…). El offline real sigue
// fuera del MVP. Va en la raíz para tener scope "/"; MapStaticAssets lo sirve con Cache-Control: no-cache.
// Al cambiar la lista de PRECACHE o offline.html, subir la versión de CACHE. Al final, las notificaciones push (9.1).
'use strict';

var CACHE = 'l133-offline-v1';
var OFFLINE_URL = '/offline.html';
// El favicon también: el navegador lo pide solo y, sin red, dejaba un error en la consola.
var PRECACHE = [OFFLINE_URL, '/favicon.ico', '/img/local133-logo-160.png', '/img/local133-logo-320.png'];

self.addEventListener('install', function (event) {
    event.waitUntil(
        caches.open(CACHE)
            .then(function (cache) { return cache.addAll(PRECACHE.map(function (url) { return new Request(url, { cache: 'reload' }); })); })
            .then(function () { return self.skipWaiting(); })
    );
});

self.addEventListener('activate', function (event) {
    event.waitUntil(
        caches.keys()
            .then(function (keys) {
                return Promise.all(keys
                    .filter(function (key) { return key.indexOf('l133-') === 0 && key !== CACHE; })
                    .map(function (key) { return caches.delete(key); }));
            })
            .then(function () { return self.clients.claim(); })
    );
});

self.addEventListener('fetch', function (event) {
    var request = event.request;
    if (request.method !== 'GET') {
        return;
    }
    var url = new URL(request.url);
    if (url.origin !== self.location.origin) {
        return;
    }

    // Navegaciones: siempre a la red; sin red, la página sin conexión.
    if (request.mode === 'navigate') {
        event.respondWith(fetch(request).catch(function () {
            return caches.match(OFFLINE_URL).then(function (response) {
                return response || Response.error();
            });
        }));
        return;
    }

    // Lo que usa offline.html: red y, sin red, la copia precargada.
    if (PRECACHE.indexOf(url.pathname) !== -1) {
        event.respondWith(fetch(request).catch(function () {
            return caches.match(url.pathname).then(function (response) {
                return response || Response.error();
            });
        }));
    }
    // Todo lo demás pasa directo a la red, sin caché.
});

// --- Notificaciones push (9.1) --------------------------------------------------------------------------------------
// El servidor manda {title, body, url, tag} cifrado. Siempre se muestra algo (userVisibleOnly): con un payload
// ilegible, un aviso genérico. Solo se abren URLs relativas del propio sitio.
var PUSH_ICON = '/icon-192.png';
var PUSH_BADGE = '/img/push-badge-96.png';

function safeUrl(url) {
    if (typeof url !== 'string' || url.charAt(0) !== '/' || url.charAt(1) === '/' || url.indexOf('\\') !== -1) {
        return '/app';
    }
    return url;
}

self.addEventListener('push', function (event) {
    var data = {};
    try {
        data = event.data ? event.data.json() : {};
    } catch (e) {
        data = {};
    }
    var title = typeof data.title === 'string' && data.title ? data.title : 'Local133';
    var options = {
        body: typeof data.body === 'string' && data.body ? data.body : 'Tienes un aviso nuevo.',
        icon: PUSH_ICON,
        badge: PUSH_BADGE,
        data: { url: safeUrl(data.url) }
    };
    if (typeof data.tag === 'string' && data.tag) {
        options.tag = data.tag;
        // Con el mismo tag, la nueva reemplaza a la anterior y vuelve a sonar.
        options.renotify = true;
    }
    event.waitUntil(self.registration.showNotification(title, options));
});

self.addEventListener('notificationclick', function (event) {
    event.notification.close();
    var target = new URL(safeUrl(event.notification.data && event.notification.data.url), self.location.origin).href;
    event.waitUntil(
        self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(function (windows) {
            for (var i = 0; i < windows.length; i++) {
                var client = windows[i];
                if (new URL(client.url).origin === self.location.origin && 'focus' in client) {
                    return client.focus().then(function (focused) {
                        return focused && 'navigate' in focused ? focused.navigate(target) : focused;
                    }).catch(function () {
                        return self.clients.openWindow(target);
                    });
                }
            }
            return self.clients.openWindow(target);
        })
    );
});

// El navegador cambió la suscripción (rara vez pasa): se vuelve a suscribir con las mismas opciones. push.js la manda
// al servidor en la siguiente página (aquí no hay token antiforgery); la vieja da 410 y el servidor la borra.
self.addEventListener('pushsubscriptionchange', function (event) {
    var options = event.oldSubscription && event.oldSubscription.options;
    if (!options) {
        return;
    }
    event.waitUntil(self.registration.pushManager.subscribe(options).catch(function () { return null; }));
});
