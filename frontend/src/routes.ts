import type { SessionState } from './session/context.ts'

const SIGN_IN_PATHS = ['/entrar', '/entrar/email', '/entrar/email/enviado']
const APP_PATHS = ['/', '/perfil', '/perfil/nome', '/perfil/instalar']

// Para onde a pessoa deve ir, ou null se pode ficar onde está:
// - quem não entrou só vê as telas de entrar;
// - quem entrou não volta para elas e, sem nome, primeiro diz como quer aparecer;
// - o link do e-mail abre para todos (pode ser outra conta).
export function redirectFor(session: SessionState, path: string): string | null {
  if (session.status === 'loading' || session.status === 'unavailable' || path === '/entrar/link') return null
  if (session.status === 'anonymous') return SIGN_IN_PATHS.includes(path) ? null : '/entrar'
  if (SIGN_IN_PATHS.includes(path) || !APP_PATHS.includes(path)) return '/'
  if (!session.user.name && path !== '/perfil/nome') return '/perfil/nome'
  return null
}

export function normalizePath(path: string): string {
  return path.length > 1 ? path.replace(/\/+$/, '') : path
}
