// Aparência escolhida pela pessoa no perfil. Fica guardada só neste navegador
// (decisão de 19/11/2026): celular e computador podem ter escolhas diferentes. Sem escolha
// guardada, o app abre sempre no claro, o "Azulejo", mesmo com o aparelho no escuro
// (decisão de 23/12/2026); o escuro e "seguir o celular" são escolhas de cada pessoa.
export type ThemePreference = 'system' | 'light' | 'dark'
export type ResolvedTheme = 'light' | 'dark'

// O mesmo nome é lido por public/theme-init.js antes de o React carregar
export const THEME_STORAGE_KEY = 'racha.theme'

const DARK_QUERY = '(prefers-color-scheme: dark)'

// Cor da barra do navegador no celular, igual ao fundo de cada tema
const THEME_COLORS: Record<ResolvedTheme, string> = { light: '#f5eedf', dark: '#1c1714' }

const DEFAULT_PREFERENCE: ThemePreference = 'light'

function isPreference(value: unknown): value is ThemePreference {
  return value === 'system' || value === 'light' || value === 'dark'
}

// Cópia em memória para quando o navegador bloqueia o armazenamento
let memoryPreference: ThemePreference = DEFAULT_PREFERENCE

// O armazenamento pode não existir ou lançar erro (aba anônima, cookies bloqueados):
// nesses casos vale a escolha feita nesta página, ou o claro, sem quebrar nada.
export function readPreference(): ThemePreference {
  try {
    const value = window.localStorage.getItem(THEME_STORAGE_KEY)
    return isPreference(value) ? value : DEFAULT_PREFERENCE
  } catch {
    return memoryPreference
  }
}

export function savePreference(preference: ThemePreference): void {
  memoryPreference = preference
  try {
    window.localStorage.setItem(THEME_STORAGE_KEY, preference)
  } catch {
    // Sem armazenamento, a escolha vale só até fechar a página
  }
}

export function systemPrefersDark(): boolean {
  return typeof window.matchMedia === 'function' && window.matchMedia(DARK_QUERY).matches
}

export function resolveTheme(preference: ThemePreference, prefersDark: boolean): ResolvedTheme {
  if (preference === 'system') return prefersDark ? 'dark' : 'light'
  return preference
}

export function applyTheme(theme: ResolvedTheme, root: HTMLElement = document.documentElement): void {
  root.dataset.theme = theme
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', THEME_COLORS[theme])
}

export function watchSystemTheme(onChange: (prefersDark: boolean) => void): () => void {
  if (typeof window.matchMedia !== 'function') return () => {}
  const query = window.matchMedia(DARK_QUERY)
  const listener = (event: MediaQueryListEvent) => onChange(event.matches)
  query.addEventListener('change', listener)
  return () => query.removeEventListener('change', listener)
}
