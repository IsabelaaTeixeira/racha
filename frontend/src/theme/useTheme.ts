import { useCallback, useEffect, useState } from 'react'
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

// Aparência atual: a escolha da pessoa e o tema que de fato está na tela.
// Com "seguir o celular", acompanha a troca do modo do aparelho sem recarregar.
export function useTheme(): {
  preference: ThemePreference
  theme: ResolvedTheme
  setPreference: (preference: ThemePreference) => void
} {
  const [preference, setPreferenceState] = useState<ThemePreference>(readPreference)
  const [prefersDark, setPrefersDark] = useState(systemPrefersDark)
  const theme = resolveTheme(preference, prefersDark)

  useEffect(() => watchSystemTheme(setPrefersDark), [])

  useEffect(() => {
    applyTheme(theme)
  }, [theme])

  const setPreference = useCallback((next: ThemePreference) => {
    savePreference(next)
    setPreferenceState(next)
  }, [])

  return { preference, theme, setPreference }
}
