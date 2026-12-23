// Excluir a conta pede um login recente (decisão de 19/11/2026): quem tocou em "Entrar de novo"
// volta à tela de excluir depois do login. Fica só nesta aba (sessionStorage), por no máximo 15
// minutos, e some ao voltar para a tela.
const STORAGE_KEY = 'racha.pending-deletion'
const LIFETIME_MS = 15 * 60 * 1000

export function rememberPendingDeletion(now: number = Date.now()): void {
  try {
    window.sessionStorage.setItem(STORAGE_KEY, String(now + LIFETIME_MS))
  } catch {
    // Sem armazenamento: depois de entrar, a pessoa abre o perfil de novo
  }
}

export function pendingDeletion(now: number = Date.now()): boolean {
  try {
    const expiresAt = Number(window.sessionStorage.getItem(STORAGE_KEY))
    if (expiresAt > now) return true
    window.sessionStorage.removeItem(STORAGE_KEY)
  } catch {
    // Armazenamento bloqueado: como se não houvesse nada guardado
  }
  return false
}

export function forgetPendingDeletion(): void {
  try {
    window.sessionStorage.removeItem(STORAGE_KEY)
  } catch {
    // Nada a fazer
  }
}
