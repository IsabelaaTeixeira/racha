// O login pelo e-mail em andamento (decisão de 20/11/2026): se o iPhone fechar o app instalado
// enquanto a pessoa lê o e-mail, ao reabrir o app volta direto para o campo do código. Guarda
// só o e-mail digitado, nunca o código, e só pelos 15 minutos em que o código vale.
const STORAGE_KEY = 'racha.pending-login'
const LIFETIME_MS = 15 * 60 * 1000

type PendingLogin = { email: string; expiresAt: number }

function isPending(value: unknown): value is PendingLogin {
  return (
    typeof value === 'object' &&
    value !== null &&
    'email' in value &&
    typeof value.email === 'string' &&
    'expiresAt' in value &&
    typeof value.expiresAt === 'number'
  )
}

export function rememberPendingLogin(email: string, now: number = Date.now()): void {
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify({ email, expiresAt: now + LIFETIME_MS }))
  } catch {
    // Sem armazenamento (aba anônima, bloqueado): se o app fechar, a pessoa pede outro código
  }
}

// O e-mail do pedido em andamento, ou null se não há pedido ou ele já venceu (aí é apagado)
export function pendingLoginEmail(now: number = Date.now()): string | null {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY)
    if (stored === null) return null
    const pending: unknown = JSON.parse(stored)
    if (isPending(pending) && pending.expiresAt > now) return pending.email
    window.localStorage.removeItem(STORAGE_KEY)
  } catch {
    // Valor estragado ou armazenamento bloqueado: como se não houvesse pedido
  }
  return null
}

export function forgetPendingLogin(): void {
  try {
    window.localStorage.removeItem(STORAGE_KEY)
  } catch {
    // Nada a apagar
  }
}
