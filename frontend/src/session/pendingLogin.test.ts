import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { forgetPendingLogin, pendingLoginEmail, rememberPendingLogin } from './pendingLogin.ts'

const NOW = Date.UTC(2026, 10, 20, 21, 40)
const MINUTE = 60 * 1000

beforeEach(() => {
  window.localStorage.clear()
})

afterEach(() => {
  vi.restoreAllMocks()
})

describe('o login pelo e-mail em andamento', () => {
  it('lembra só o e-mail, pelos 15 minutos em que o código vale', () => {
    rememberPendingLogin('lia@exemplo.com', NOW)
    expect(pendingLoginEmail(NOW + 14 * MINUTE)).toBe('lia@exemplo.com')
    // Só o e-mail e o vencimento: nunca o código
    const stored: unknown = JSON.parse(window.localStorage.getItem('racha.pending-login')!)
    expect(stored).toEqual({ email: 'lia@exemplo.com', expiresAt: NOW + 15 * MINUTE })
  })

  it('depois de 15 minutos, esquece e apaga', () => {
    rememberPendingLogin('lia@exemplo.com', NOW)
    expect(pendingLoginEmail(NOW + 15 * MINUTE)).toBeNull()
    expect(window.localStorage.getItem('racha.pending-login')).toBeNull()
  })

  it('esquece quando pedido', () => {
    rememberPendingLogin('lia@exemplo.com', NOW)
    forgetPendingLogin()
    expect(pendingLoginEmail(NOW)).toBeNull()
  })

  it('um valor estragado conta como nenhum pedido', () => {
    window.localStorage.setItem('racha.pending-login', '{"email": 1')
    expect(pendingLoginEmail(NOW)).toBeNull()
    window.localStorage.setItem('racha.pending-login', JSON.stringify({ email: 'lia@exemplo.com' }))
    expect(pendingLoginEmail(NOW)).toBeNull()
  })

  it('sem armazenamento, segue sem lembrar e sem quebrar', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('bloqueado', 'SecurityError')
    })
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('bloqueado', 'SecurityError')
    })
    expect(() => rememberPendingLogin('lia@exemplo.com', NOW)).not.toThrow()
    expect(pendingLoginEmail(NOW)).toBeNull()
  })
})
