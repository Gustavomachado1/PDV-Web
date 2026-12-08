const CACHE_NAME = "pdv-offline-shell-v4";
const OFFLINE_PAGE = "/pdv-offline.html";
const PRECACHE_URLS = [
    OFFLINE_PAGE,
    "/manifest.webmanifest",
    "/pdv-icon.svg",
    "/js/pdv-offline.js",
    "/js/offlineCatalogStore.js"
];

self.addEventListener("install", event => {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then(cache => cache.addAll(PRECACHE_URLS))
            .then(() => self.skipWaiting())
    );
});

self.addEventListener("activate", event => {
    event.waitUntil(
        caches.keys()
            .then(keys => Promise.all(keys
                .filter(key => key.startsWith("pdv-offline-shell-") && key !== CACHE_NAME)
                .map(key => caches.delete(key))))
            .then(() => self.clients.claim())
    );
});

self.addEventListener("fetch", event => {
    const request = event.request;
    const url = new URL(request.url);

    if (request.method !== "GET" || url.origin !== self.location.origin) {
        return;
    }

    if (request.mode === "navigate" && (url.pathname === "/pdv" || url.pathname === "/pdv/")) {
        event.respondWith(
            fetch(request).catch(async () => {
                const cachedPage = await caches.match(OFFLINE_PAGE);
                return cachedPage ?? Response.error();
            })
        );
        return;
    }

    if (PRECACHE_URLS.includes(url.pathname)) {
        event.respondWith(
            caches.match(request).then(cached => cached ?? fetch(request))
        );
    }
});
