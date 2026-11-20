// Registro do service worker (src/pwa/sw.ts) e a regra das versões novas, decidida em
// 20/11/2026: a versão nova baixa em segundo plano e só entra na próxima abertura do app,
// antes de qualquer tela, para nunca trocar no meio de uma despesa.

const UPDATE_CHECK_INTERVAL = 60 * 60 * 1000
// Se a versão nova não assumir logo (o que não deveria acontecer), o app abre na atual
const ACTIVATION_TIMEOUT = 3000

// Na abertura: se uma versão nova já baixou e está esperando, ela assume agora e a página
// recarrega uma vez. Devolve true quando a página vai recarregar (não desenhe nada).
export async function applyWaitingUpdate(
  container: ServiceWorkerContainer,
  reload: () => void = () => window.location.reload(),
): Promise<boolean> {
  const registration = await container.getRegistration()
  const waiting = registration?.waiting
  // Sem versão esperando, ou na primeira visita (nada controla a página ainda): segue normal
  if (!waiting || !container.controller) return false

  const activated = await new Promise<boolean>((resolve) => {
    const timer = window.setTimeout(() => resolve(false), ACTIVATION_TIMEOUT)
    container.addEventListener(
      'controllerchange',
      () => {
        window.clearTimeout(timer)
        resolve(true)
      },
      { once: true },
    )
    waiting.postMessage('skip-waiting')
  })
  if (activated) reload()
  return activated
}

export function registerServiceWorker(container: ServiceWorkerContainer): void {
  container.register('/sw.js').then(
    (registration) => {
      // O app instalado pode passar dias aberto em segundo plano. Ao voltar para ele, procura
      // versão nova (no máximo uma vez por hora): ela baixa agora e entra na próxima abertura.
      let lastCheck = Date.now()
      document.addEventListener('visibilitychange', () => {
        if (document.visibilityState !== 'visible' || Date.now() - lastCheck < UPDATE_CHECK_INTERVAL) return
        lastCheck = Date.now()
        registration.update().catch(() => {
          // Sem internet agora: tenta de novo na próxima volta ao app
        })
      })
    },
    () => {
      // Sem service worker (navegador antigo, alguns modos privados), o site funciona igual,
      // só não abre sem internet
    },
  )
}
