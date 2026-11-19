import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { applyTheme, readPreference, resolveTheme, savePreference, THEME_STORAGE_KEY } from './theme.ts'
import { useTheme } from './useTheme.ts'

// Simula o modo do aparelho, que o jsdom não tem
function mockSystemTheme(dark: boolean) {
  const listeners = new Set<(event: MediaQueryListEvent) => void>()
  const query = {
    matches: dark,
    addEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.add(listener),
    removeEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.delete(listener),
  }
  vi.stubGlobal('matchMedia', vi.fn().mockReturnValue(query))
  return {
    change(next: boolean) {
      query.matches = next
      listeners.forEach((listener) => listener({ matches: next } as MediaQueryListEvent))
    },
  }
}

beforeEach(() => {
  window.localStorage.clear()
  delete document.documentElement.dataset.theme
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('aparência', () => {
  it('"seguir o celular" acompanha o modo do aparelho', () => {
    expect(resolveTheme('system', true)).toBe('dark')
    expect(resolveTheme('system', false)).toBe('light')
    expect(resolveTheme('light', true)).toBe('light')
    expect(resolveTheme('dark', false)).toBe('dark')
  })

  it('guarda a escolha no navegador, e "seguir o celular" apaga a escolha guardada', () => {
    savePreference('dark')
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark')
    expect(readPreference()).toBe('dark')
    savePreference('system')
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBeNull()
    expect(readPreference()).toBe('system')
  })

  it('ignora valores estranhos guardados e volta para "seguir o celular"', () => {
    window.localStorage.setItem(THEME_STORAGE_KEY, 'roxo')
    expect(readPreference()).toBe('system')
  })

  it('não quebra quando o navegador bloqueia o armazenamento', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('bloqueado', 'SecurityError')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('bloqueado', 'SecurityError')
    })
    expect(readPreference()).toBe('system')
    expect(() => savePreference('dark')).not.toThrow()
  })

  it('aplica o tema no documento e na cor da barra do navegador', () => {
    const meta = document.createElement('meta')
    meta.name = 'theme-color'
    document.head.append(meta)
    applyTheme('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')
    expect(meta.content).toBe('#1c1714')
    meta.remove()
  })

  it('o hook segue o aparelho e troca sozinho quando o modo do aparelho muda', () => {
    const system = mockSystemTheme(false)
    const { result } = renderHook(() => useTheme())
    expect(result.current.theme).toBe('light')
    expect(document.documentElement.dataset.theme).toBe('light')
    act(() => system.change(true))
    expect(result.current.theme).toBe('dark')
    expect(document.documentElement.dataset.theme).toBe('dark')
  })

  it('a escolha da pessoa vale mais que o modo do aparelho e fica guardada', () => {
    mockSystemTheme(true)
    const { result } = renderHook(() => useTheme())
    act(() => result.current.setPreference('light'))
    expect(result.current.theme).toBe('light')
    expect(document.documentElement.dataset.theme).toBe('light')
    expect(window.localStorage.getItem(THEME_STORAGE_KEY)).toBe('light')
  })
})
