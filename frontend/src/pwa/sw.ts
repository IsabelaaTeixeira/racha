// Service worker do app instalado, escrito à mão em vez de vir de uma biblioteca: o plugin
// de PWA do Vite traria mais de 300 pacotes ao projeto para fazer o mesmo que este arquivo.
//
// Ele guarda os arquivos do site, para o app abrir mesmo sem internet (e então avisar que
// está sem internet), e nunca guarda nada da API (veja routing.ts). A lista de arquivos e a
// versão são escritas no build, por vite-plugins/service-worker.ts.
import { routeFor } from './routing.ts'

declare const __PRECACHE_URLS__: string[]
declare const __BUILD_VERSION__: string

const worker = self as unknown as ServiceWorkerGlobalScope
const CACHE = `racha-${__BUILD_VERSION__}`
const SHELL = '/index.html'

// Baixa a versão em segundo plano. Se já existe uma versão rodando, a nova fica esperando e
// só assume na próxima abertura do app (src/pwa/serviceWorker.ts), nunca no meio de uma tarefa.
worker.addEventListener('install', (event) => {
  event.waitUntil(
    caches
      .open(CACHE)
      .then((cache) => cache.addAll(__PRECACHE_URLS__.map((url) => new Request(url, { cache: 'no-cache' })))),
  )
})

// Ao assumir, apaga os arquivos guardados pelas versões anteriores
worker.addEventListener('activate', (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((keys) =>
        Promise.all(keys.filter((key) => key.startsWith('racha-') && key !== CACHE).map((key) => caches.delete(key))),
      ),
  )
})

// Pedido do próprio app, na abertura, quando há uma versão nova esperando
worker.addEventListener('message', (event) => {
  if (event.data === 'skip-waiting') void worker.skipWaiting()
})

worker.addEventListener('fetch', (event) => {
  const { request } = event
  const route = routeFor(new URL(request.url), request.method, request.mode, worker.location.origin)
  if (route === 'network') return
  event.respondWith(fromCache(route === 'shell' ? SHELL : request).then((cached) => cached ?? fetch(request)))
})

async function fromCache(request: RequestInfo): Promise<Response | undefined> {
  const cache = await caches.open(CACHE)
  return cache.match(request)
}
