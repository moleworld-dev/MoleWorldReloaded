const build = __MOLEWORLD_OFFLINE__;
const scope = self.registration.scope;
const prefix = 'moleworld-offline:' + scope + ':';
const cacheName = prefix + build.version;
const files = new Map(build.files.map(([path, integrity]) => [new URL(path, scope).href, integrity]));

self.addEventListener('install', event => {
    event.waitUntil((async () => {
        const cache = await caches.open(cacheName);
        const requests = Array.from(files, ([url, integrity]) => new Request(url, { integrity, cache: 'reload' }));
        try {
            await cache.addAll(requests);
        } catch (error) {
            await caches.delete(cacheName);
            throw error;
        }
    })());
});

self.addEventListener('activate', event => {
    event.waitUntil((async () => {
        for (const name of await caches.keys()) {
            if (name.startsWith(prefix) && name !== cacheName) await caches.delete(name);
        }
        await self.clients.claim();
    })());
});

self.addEventListener('fetch', event => {
    if (event.request.method !== 'GET') return;
    const url = new URL(event.request.url);
    url.search = '';
    if (url.href === scope) url.pathname += 'index.html';
    if (!files.has(url.href)) return;
    event.respondWith((async () => {
        const cache = await caches.open(cacheName);
        return await cache.match(url.href) ?? fetch(event.request);
    })());
});
