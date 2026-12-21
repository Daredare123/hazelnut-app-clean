const CACHE_NAME = 'arenahazelnut-app-v3';

// Firebase Messaging shares this service worker with the PWA cache so both
// offline support and background push notifications work under one scope.
let firebaseMessaging = null;
try {
    importScripts('https://www.gstatic.com/firebasejs/8.10.1/firebase-app.js');
    importScripts('https://www.gstatic.com/firebasejs/8.10.1/firebase-messaging.js');
    firebase.initializeApp({
        apiKey: 'AIzaSyDfhE0OubxHF-EEN_LkRm1Nm79gLraRM0Q',
        authDomain: 'hazelnutarena-e2297.firebaseapp.com',
        projectId: 'hazelnutarena-e2297',
        storageBucket: 'hazelnutarena-e2297.firebasestorage.app',
        messagingSenderId: '279698258773',
        appId: '1:279698258773:web:010cdbdbbe201ecde78ddc'
    });
    firebaseMessaging = firebase.messaging();
    firebaseMessaging.setBackgroundMessageHandler(function (payload) {
        const title = payload.notification?.title || payload.data?.title || 'Arenahazelnut';
        const options = {
            body: payload.notification?.body || payload.data?.body || '',
            icon: '/icons/icon-192.svg',
            badge: '/icons/icon-192.svg',
            data: { url: payload.data?.url || '/Dashboard' }
        };
        return self.registration.showNotification(title, options);
    });
} catch (error) {
    // The PWA still works offline if Firebase is unavailable.
    console.warn('[Arenahazelnut] Firebase Messaging is unavailable.', error);
}
const STATIC_ASSETS = [
    '/css/site.css',
    '/js/site.js',
    '/pwa.webmanifest',
    '/favicon.ico',
    '/icons/icon-192.svg',
    '/icons/icon-512.svg',
    '/offline.html'
];

self.addEventListener('install', function (event) {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then(function (cache) { return cache.addAll(STATIC_ASSETS); })
            .then(function () { return self.skipWaiting(); })
    );
});

self.addEventListener('activate', function (event) {
    event.waitUntil(
        caches.keys().then(function (keys) {
            return Promise.all(keys
                .filter(function (key) { return key !== CACHE_NAME; })
                .map(function (key) { return caches.delete(key); }));
        }).then(function () { return self.clients.claim(); })
    );
});

self.addEventListener('fetch', function (event) {
    if (event.request.method !== 'GET' || event.request.url.startsWith('chrome-extension://')) {
        return;
    }

    const requestUrl = new URL(event.request.url);
    if (requestUrl.origin !== self.location.origin) {
        return;
    }

    if (event.request.mode === 'navigate') {
        event.respondWith(
            fetch(event.request).catch(function () {
                return caches.match('/offline.html');
            })
        );
        return;
    }

    event.respondWith(
        caches.match(event.request).then(function (cachedResponse) {
            return cachedResponse || fetch(event.request).then(function (networkResponse) {
                if (networkResponse.ok && (requestUrl.pathname.startsWith('/css/') || requestUrl.pathname.startsWith('/js/') || requestUrl.pathname.startsWith('/icons/'))) {
                    const responseCopy = networkResponse.clone();
                    caches.open(CACHE_NAME).then(function (cache) { cache.put(event.request, responseCopy); });
                }
                return networkResponse;
            });
        })
    );
});

self.addEventListener('notificationclick', function (event) {
    event.notification.close();
    const target = event.notification.data?.url || '/Dashboard';
    event.waitUntil(clients.matchAll({ type: 'window', includeUncontrolled: true }).then(function (windowClients) {
        for (const client of windowClients) {
            if ('focus' in client) {
                client.navigate(target);
                return client.focus();
            }
        }
        return clients.openWindow(target);
    }));
});
