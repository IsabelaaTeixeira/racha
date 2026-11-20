import type { GroupKind } from './api/groups.ts'
import type { SessionState } from './session/context.ts'

const SIGN_IN_PATHS = ['/entrar', '/entrar/email', '/entrar/email/enviado']
const APP_PATHS = ['/', '/perfil', '/perfil/nome', '/perfil/instalar']

// Um racha novo: /novo/rapido ou /novo/fixo
const NEW_GROUP_PATHS: Record<string, GroupKind> = { '/novo/rapido': 'quick', '/novo/fixo': 'ongoing' }

export function newGroupKind(path: string): GroupKind | null {
  return NEW_GROUP_PATHS[path] ?? null
}

// A tela de um racha: /rachas/<id> (resumo) e /rachas/<id>/<aba>
export type GroupTab = 'resumo' | 'contas' | 'pessoas' | 'historico'
const GROUP_PATH = /^\/rachas\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})(?:\/(contas|pessoas|historico))?$/

export function parseGroupPath(path: string): { id: string; tab: GroupTab } | null {
  const match = GROUP_PATH.exec(path)
  return match ? { id: match[1], tab: (match[2] as GroupTab | undefined) ?? 'resumo' } : null
}

export function groupPath(id: string, tab: GroupTab = 'resumo'): string {
  return tab === 'resumo' ? `/rachas/${id}` : `/rachas/${id}/${tab}`
}

function isAppPath(path: string): boolean {
  return APP_PATHS.includes(path) || newGroupKind(path) !== null || parseGroupPath(path) !== null
}

// Para onde a pessoa deve ir, ou null se pode ficar onde está:
// - quem não entrou só vê as telas de entrar;
// - quem entrou não volta para elas e, sem nome, primeiro diz como quer aparecer;
// - o link do e-mail abre para todos (pode ser outra conta).
export function redirectFor(session: SessionState, path: string): string | null {
  if (session.status === 'loading' || session.status === 'unavailable' || path === '/entrar/link') return null
  if (session.status === 'anonymous') return SIGN_IN_PATHS.includes(path) ? null : '/entrar'
  if (SIGN_IN_PATHS.includes(path) || !isAppPath(path)) return '/'
  if (!session.user.name && path !== '/perfil/nome') return '/perfil/nome'
  return null
}

export function normalizePath(path: string): string {
  return path.length > 1 ? path.replace(/\/+$/, '') : path
}
