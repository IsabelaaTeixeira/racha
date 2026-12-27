import { CHANGE_EVENT } from '../router/router.ts'

// Registro do service worker (src/pwa/sw.ts) e a regra das versões novas. Quem abre o app com
// internet já recebe a versão mais nova (src/pwa/shell.ts). O que sobra é a página que ficou
// aberta enquanto uma versão nova saía: ela recarrega sozinha, mas só numa tela sem nada
// digitado, para nunca trocar no meio de uma despesa (decisões de 20/11 e 27/12/2026).

const UPDATE_CHECK_INTERVAL = 60 * 60 * 1000

// Os arquivos do build que esta página carregou. O nome deles muda quando o conteúdo muda.
function loadedAssets(): string[] {
  return [...document.querySelectorAll('script[src], link[rel="stylesheet"]')]
    .map((element) => element.getAttribute('src') ?? element.getAttribute('href') ?? '')
    .filter((url) => url.startsWith('/assets/'))
}

// Se a página aberta é de uma versão anterior à do service worker que acabou de assumir: o
// index.html que ele guarda não cita mais os arquivos dela
export async function isOutdated(assets: string[] = loadedAssets()): Promise<boolean> {
  const response = await fetch('/index.html')
  if (!response.ok) return false
  const html = await response.text()
  return assets.some((url) => !html.includes(url))
}

// As telas em que não há nada digitado nem escolhido: podem recarregar sozinhas para trocar de
// versão. As outras esperam a pessoa sair delas.
export function canReload(path: string): boolean {
  return /^\/(entrar|privacidade|termos|encerrados|r\/[^/]+)?$/.test(path)
}

// Recarrega agora, se a tela permite, ou assim que a pessoa chegar a uma que permita
export function reloadWhenSafe(reload: () => void = () => window.location.reload()): void {
  function attempt() {
    if (!canReload(window.location.pathname)) return
    stop()
    reload()
  }
  function stop() {
    window.removeEventListener(CHANGE_EVENT, attempt)
    window.removeEventListener('popstate', attempt)
  }
  window.addEventListener(CHANGE_EVENT, attempt)
  window.addEventListener('popstate', attempt)
  attempt()
}

export function registerServiceWorker(container: ServiceWorkerContainer): void {
  // Um service worker novo assumiu com a página aberta. Na primeira visita isto não acontece:
  // ele só passa a controlar a página na abertura seguinte.
  let reloading = false
  container.addEventListener('controllerchange', () => {
    isOutdated().then(
      (outdated) => {
        if (!outdated || reloading) return
        reloading = true
        reloadWhenSafe()
      },
      () => {
        // Sem internet agora: a versão nova entra na próxima abertura
      },
    )
  })

  container.register('/sw.js').then(
    (registration) => {
      // O app instalado pode passar dias aberto em segundo plano. Ao voltar para ele, procura
      // versão nova (no máximo uma vez por hora).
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
