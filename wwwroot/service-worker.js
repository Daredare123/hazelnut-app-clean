const CACHE_NAME = 'arenahazelnut-app-v2';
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
