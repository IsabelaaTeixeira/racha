import { useSyncExternalStore } from 'react'

// Roteador mínimo, sem biblioteca: o app tem poucas telas e endereços simples. Usa o
// histórico do navegador (voltar e avançar funcionam) e avisa quem ouve a cada troca.

export type Location = { pathname: string; hash: string; state: unknown }

export const CHANGE_EVENT = 'racha:navigate'
let snapshot: Location | null = null

function read(): Location {
  const { pathname, hash } = window.location
  const state: unknown = window.history.state
  if (!snapshot || snapshot.pathname !== pathname || snapshot.hash !== hash || snapshot.state !== state) {
    snapshot = { pathname, hash, state }
  }
  return snapshot
}

function subscribe(onChange: () => void): () => void {
  window.addEventListener('popstate', onChange)
  window.addEventListener(CHANGE_EVENT, onChange)
  return () => {
    window.removeEventListener('popstate', onChange)
    window.removeEventListener(CHANGE_EVENT, onChange)
  }
}

export function useLocation(): Location {
  return useSyncExternalStore(subscribe, read)
}

// Troca de tela. "state" leva dados entre telas sem pôr na URL (ex.: o e-mail digitado).
export function navigate(to: string, options: { replace?: boolean; state?: unknown } = {}): void {
  const state = options.state ?? null
  if (options.replace) window.history.replaceState(state, '', to)
  else window.history.pushState(state, '', to)
  window.scrollTo?.(0, 0)
  window.dispatchEvent(new Event(CHANGE_EVENT))
  // Leva o foco ao título da tela nova, depois que ela aparece: quem usa leitor de tela
  // ouve onde chegou, e quem usa teclado continua do topo da tela
  window.setTimeout(focusScreenTitle, 0)
}

function focusScreenTitle() {
  const title = document.querySelector<HTMLElement>('h1')
  if (!title) return
  title.setAttribute('tabindex', '-1')
  title.focus({ preventScroll: true })
}

// O aviso que uma tela deixa para a próxima no state (ex.: "Você saiu de Bar do Zé...")
export function noticeFrom(state: unknown): string | null {
  return state && typeof state === 'object' && 'notice' in state && typeof state.notice === 'string' ? state.notice : null
}
