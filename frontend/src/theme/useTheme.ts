import { useEffect, useSyncExternalStore } from 'react'
import {
  applyTheme,
  readPreference,
  resolveTheme,
  savePreference,
  systemPrefersDark,
  watchSystemTheme,
  type ResolvedTheme,
  type ThemePreference,
} from './theme.ts'

// A aparência fica num lugar só, compartilhado por todas as telas: mudar no perfil vale para
// o app inteiro, e a troca de modo do aparelho chega a todo mundo junto.
const listeners = new Set<() => void>()

function emit() {
  listeners.forEach((listener) => listener())
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener)
  const stopWatching = watchSystemTheme(emit)
  return () => {
    listeners.delete(listener)
    stopWatching()
  }
}

// Lê sempre do armazenamento e do aparelho: é barato e não deixa cópia desatualizada
function getSnapshot(): string {
  return `${readPreference()}|${systemPrefersDark() ? 'dark' : 'light'}`
}

export function setThemePreference(preference: ThemePreference): void {
  savePreference(preference)
  emit()
}

// Aparência atual: a escolha da pessoa e o tema que de fato está na tela.
// Com "seguir o celular", acompanha a troca do modo do aparelho sem recarregar.
export function useTheme(): {
  preference: ThemePreference
  theme: ResolvedTheme
  setPreference: (preference: ThemePreference) => void
} {
  const [preference, system] = useSyncExternalStore(subscribe, getSnapshot).split('|') as [ThemePreference, string]
  const theme = resolveTheme(preference, system === 'dark')

  useEffect(() => {
    applyTheme(theme)
  }, [theme])

  return { preference, theme, setPreference: setThemePreference }
}
