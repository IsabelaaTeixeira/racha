import { useSyncExternalStore } from 'react'

// O botão "Instalar o app" do perfil (decisão de 20/11/2026). Os navegadores baseados no
// Chrome (Chrome, Edge, Samsung Internet) avisam que dá para instalar com o evento
// beforeinstallprompt; o app guarda esse evento e abre a instalação quando a pessoa toca no
// botão. Nos outros (Safari, Firefox), o botão leva ao passo a passo de cada aparelho.

// O evento ainda não está nos tipos do TypeScript, porque só existe nos navegadores do Chrome
interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>
}

export type InstallState = { installed: boolean; canPrompt: boolean }
export type InstallPlatform = 'ios' | 'android' | 'desktop'

let promptEvent: BeforeInstallPromptEvent | null = null
let installedNow = false
let state: InstallState = { installed: false, canPrompt: false }
const listeners = new Set<() => void>()

// Aberto pelo ícone da tela inicial: o app já está instalado
export function isStandalone(): boolean {
  const displayMode =
    typeof window.matchMedia === 'function' && window.matchMedia('(display-mode: standalone)').matches
  // O iPhone não usa display-mode, e sim navigator.standalone
  return displayMode || (navigator as Navigator & { standalone?: boolean }).standalone === true
}

function publish() {
  state = { installed: installedNow || isStandalone(), canPrompt: promptEvent !== null }
  for (const listener of listeners) listener()
}

// Começa a ouvir antes de o React desenhar a primeira tela (src/main.tsx): o navegador pode
// avisar logo na abertura. Devolve a função que para de ouvir (usada nos testes).
export function watchInstall(target: Window = window): () => void {
  promptEvent = null
  installedNow = false
  const onPrompt = (event: Event) => {
    // Sem isto, o Chrome mostra a própria faixa de instalar em qualquer tela; a escolha foi o
    // botão só no perfil, sem nada nas outras telas
    event.preventDefault()
    promptEvent = event as BeforeInstallPromptEvent
    publish()
  }
  const onInstalled = () => {
    installedNow = true
    promptEvent = null
    publish()
  }
  target.addEventListener('beforeinstallprompt', onPrompt)
  target.addEventListener('appinstalled', onInstalled)
  publish()
  return () => {
    target.removeEventListener('beforeinstallprompt', onPrompt)
    target.removeEventListener('appinstalled', onInstalled)
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

export function useInstall(): InstallState {
  return useSyncExternalStore(subscribe, () => state)
}

// Abre a instalação do navegador. Devolve false quando o navegador não oferece: aí o app
// mostra o passo a passo. O evento só pode ser usado uma vez.
export async function promptInstall(): Promise<boolean> {
  const event = promptEvent
  if (!event) return false
  promptEvent = null
  publish()
  await event.prompt()
  return true
}

// Qual passo a passo mostrar. O iPad se apresenta como Mac, mas tem tela de toque.
export function installPlatform(
  userAgent: string = navigator.userAgent,
  touchPoints: number = navigator.maxTouchPoints,
): InstallPlatform {
  if (/iPhone|iPad|iPod/.test(userAgent) || (/Macintosh/.test(userAgent) && touchPoints > 1)) return 'ios'
  if (/Android/.test(userAgent)) return 'android'
  return 'desktop'
}
