// Service worker do app instalado, escrito à mão em vez de vir de uma biblioteca: o plugin
// de PWA do Vite traria mais de 300 pacotes ao projeto para fazer o mesmo que este arquivo.
//
// Ele guarda os arquivos do site, para o app abrir mesmo sem internet (e então avisar que
// está sem internet), e nunca guarda nada da API (veja routing.ts). Com internet, a página vem do
// servidor, sempre na versão mais nova (veja shell.ts). A lista de arquivos e a
// versão são escritas no build, por vite-plugins/service-worker.ts.
import { routeFor } from './routing.ts'
import { openShell } from './shell.ts'

declare const __PRECACHE_URLS__: string[]
declare const __BUILD_VERSION__: string

const worker = self as unknown as ServiceWorkerGlobalScope
const CACHE = `racha-v2-${__BUILD_VERSION__}`
// Até 27/12/2026, a página vinha sempre do cache, e a versão nova só aparecia na segunda abertura
const OLD_CACHE = /^racha-[0-9a-f]{16}$/
const SHELL = '/index.html'

// Baixa a versão em segundo plano e assume assim que termina. Isso não mexe na página aberta, que
// continua com o código que já carregou (quando ela recarrega: src/pwa/serviceWorker.ts).
worker.addEventListener('install', (event) => {
  event.waitUntil(
    caches
      .open(CACHE)
      .then((cache) => cache.addAll(__PRECACHE_URLS__.map((url) => new Request(url, { cache: 'no-cache' }))))
      .then(() => worker.skipWaiting()),
  )
})

// Ao assumir, apaga os arquivos guardados pelas versões anteriores
worker.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys().then(async (keys) => {
      await Promise.all(keys.filter((key) => key.startsWith('racha-') && key !== CACHE).map((key) => caches.delete(key)))
      if (keys.some((key) => OLD_CACHE.test(key))) await reloadOldPages()
    }),
  )
})

// A passagem do jeito antigo para este, uma vez em cada navegador: a página aberta é velha e não
// sabe se recarregar, então quem recarrega é o service worker, só no início e na tela de entrar,
// onde não há nada digitado. As outras trocam na abertura seguinte.
async function reloadOldPages() {
  for (const client of await worker.clients.matchAll({ type: 'window' })) {
    // Sem esperar: a página nova só abre depois que o "activate" termina
    if (['/', '/entrar'].includes(new URL(client.url).pathname)) void client.navigate(client.url).catch(() => {})
  }
}

worker.addEventListener('fetch', (event) => {
  const { request } = event
  const route = routeFor(new URL(request.url), request.method, request.mode, worker.location.origin)
  if (route === 'network') return
  event.respondWith(
    route === 'shell'
      ? openShell(
          (signal) => fetch(SHELL, { cache: 'no-cache', signal }),
          () => fromCache(SHELL),
        )
      : fromCache(request).then((cached) => cached ?? fetch(request)),
  )
})

async function fromCache(request: RequestInfo): Promise<Response | undefined> {
  const cache = await caches.open(CACHE)
  return cache.match(request)
}
