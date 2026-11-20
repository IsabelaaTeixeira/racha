import { describe, expect, it } from 'vitest'
import { routeFor } from './routing.ts'

const ORIGIN = 'https://racha.dev'
const route = (path: string, method = 'GET', mode: RequestMode = 'cors') =>
  routeFor(new URL(path, ORIGIN), method, mode, ORIGIN)

describe('de onde o service worker responde', () => {
  it('a API sempre vai para a rede, inclusive navegando (login com Google)', () => {
    expect(route('/api/me')).toBe('network')
    expect(route('/api/auth/google', 'GET', 'navigate')).toBe('network')
    expect(route('/api/auth/google/callback?code=x', 'GET', 'navigate')).toBe('network')
    expect(route('/api')).toBe('network')
  })

  it('pedidos que mudam dados e outros sites nunca passam pelo cache', () => {
    expect(route('/perfil', 'POST', 'navigate')).toBe('network')
    expect(routeFor(new URL('https://accounts.google.com/x'), 'GET', 'navigate', ORIGIN)).toBe('network')
  })

  it('as telas do app abrem da página guardada', () => {
    expect(route('/', 'GET', 'navigate')).toBe('shell')
    expect(route('/perfil/nome', 'GET', 'navigate')).toBe('shell')
    expect(route('/entrar/link', 'GET', 'navigate')).toBe('shell')
  })

  it('os arquivos do site vêm do cache', () => {
    expect(route('/assets/index-abc.js')).toBe('cache')
    expect(route('/icon-192.png', 'GET', 'no-cors')).toBe('cache')
  })

  it('um caminho que só começa com "api" não é a API', () => {
    expect(route('/apitos', 'GET', 'navigate')).toBe('shell')
  })
})
