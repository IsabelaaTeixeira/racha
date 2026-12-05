import type { PixKeyType } from '../api/pix.ts'

// A chave que a pessoa digitou antes de o app pedir para entrar de novo (trocar a chave pede um
// login recente; escolha de 05/12/2026). Fica só nesta aba (sessionStorage), por no máximo 15
// minutos, e some ao voltar para a tela da chave.
const STORAGE_KEY = 'racha.pending-pix'
const LIFETIME_MS = 15 * 60 * 1000

export type PendingPix = { type: PixKeyType; value: string }

export function rememberPendingPix(pix: PendingPix, now: number = Date.now()): void {
  try {
    window.sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ ...pix, expiresAt: now + LIFETIME_MS }))
  } catch {
    // Sem armazenamento: depois de entrar, a pessoa digita a chave de novo
  }
}

export function pendingPix(now: number = Date.now()): PendingPix | null {
  try {
    const stored = window.sessionStorage.getItem(STORAGE_KEY)
    if (stored === null) return null
    const value: unknown = JSON.parse(stored)
    if (
      typeof value === 'object' &&
      value !== null &&
      'type' in value &&
      typeof value.type === 'string' &&
      ['cpf', 'phone', 'email', 'random'].includes(value.type) &&
      'value' in value &&
      typeof value.value === 'string' &&
      'expiresAt' in value &&
      typeof value.expiresAt === 'number' &&
      value.expiresAt > now
    ) {
      return { type: value.type as PixKeyType, value: value.value }
    }
    window.sessionStorage.removeItem(STORAGE_KEY)
  } catch {
    // Valor estragado ou armazenamento bloqueado: como se não houvesse chave guardada
  }
  return null
}

export function forgetPendingPix(): void {
  try {
    window.sessionStorage.removeItem(STORAGE_KEY)
  } catch {
    // Nada a fazer
  }
}
