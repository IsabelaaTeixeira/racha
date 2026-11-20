import type { InviteChoice } from '../api/groups.ts'

// O convite em andamento: quem abriu o convite sem estar conectado escolhe o nome, entra (com o
// Google ou pelo e-mail) e volta para o convite com a escolha marcada. Guarda o código do link
// (que a pessoa já tem) e a escolha, por no máximo uma hora, e some ao voltar ao convite.
const STORAGE_KEY = 'racha.pending-invite'
const LIFETIME_MS = 60 * 60 * 1000

export type PendingInvite = { token: string; choice: InviteChoice | null }

export function rememberPendingInvite(token: string, choice: InviteChoice | null, now: number = Date.now()): void {
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify({ token, choice, expiresAt: now + LIFETIME_MS }))
  } catch {
    // Sem armazenamento: depois de entrar, a pessoa abre o link do convite de novo
  }
}

export function pendingInvite(now: number = Date.now()): PendingInvite | null {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY)
    if (stored === null) return null
    const value: unknown = JSON.parse(stored)
    if (
      typeof value === 'object' &&
      value !== null &&
      'token' in value &&
      typeof value.token === 'string' &&
      'expiresAt' in value &&
      typeof value.expiresAt === 'number' &&
      value.expiresAt > now
    ) {
      const choice = 'choice' in value ? parseChoice(value.choice) : null
      return { token: value.token, choice }
    }
    window.localStorage.removeItem(STORAGE_KEY)
  } catch {
    // Valor estragado ou armazenamento bloqueado: como se não houvesse convite
  }
  return null
}

function parseChoice(value: unknown): InviteChoice | null {
  if (typeof value !== 'object' || value === null) return null
  if ('memberId' in value && typeof value.memberId === 'string') return { memberId: value.memberId }
  if ('name' in value && typeof value.name === 'string') return { name: value.name }
  return null
}

export function forgetPendingInvite(): void {
  try {
    window.localStorage.removeItem(STORAGE_KEY)
  } catch {
    // Nada a apagar
  }
}
