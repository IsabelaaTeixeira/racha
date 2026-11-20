import { describe, expect, it } from 'vitest'
import { normalizePath, redirectFor } from './routes.ts'
import type { SessionState } from './session/context.ts'

const anonymous: SessionState = { status: 'anonymous' }
const named: SessionState = { status: 'authenticated', user: { id: '1', email: 'lia@exemplo.com', name: 'Lia' } }
const unnamed: SessionState = { status: 'authenticated', user: { id: '1', email: 'lia@exemplo.com', name: null } }

describe('para onde cada pessoa vai', () => {
  it.each([
    [anonymous, '/', '/entrar'],
    [anonymous, '/perfil', '/entrar'],
    [anonymous, '/entrar/email', null],
    [anonymous, '/entrar/link', null],
    [named, '/entrar', '/'],
    [named, '/qualquer-coisa', '/'],
    [named, '/perfil', null],
    [named, '/perfil/instalar', null],
    [anonymous, '/perfil/instalar', '/entrar'],
    [named, '/entrar/link', null],
    [unnamed, '/', '/perfil/nome'],
    [unnamed, '/perfil', '/perfil/nome'],
    [unnamed, '/perfil/nome', null],
  ] as const)('%o em %s vai para %s', (session, path, expected) => {
    expect(redirectFor(session, path)).toBe(expected)
  })

  it('enquanto carrega, ninguém é mandado para lugar nenhum', () => {
    expect(redirectFor({ status: 'loading' }, '/perfil')).toBeNull()
  })

  it('ignora a barra no fim do endereço', () => {
    expect(normalizePath('/perfil/')).toBe('/perfil')
    expect(normalizePath('/')).toBe('/')
  })
})
