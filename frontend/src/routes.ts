import type { GroupKind } from './api/groups.ts'
import type { SessionState } from './session/context.ts'

const SIGN_IN_PATHS = ['/entrar', '/entrar/email', '/entrar/email/enviado']
// A privacidade e os termos: abrem para todos, tenham entrado ou não
const LEGAL_PATHS = ['/privacidade', '/termos']

export function isLegalPath(path: string): boolean {
  return LEGAL_PATHS.includes(path)
}
const APP_PATHS = ['/', '/encerrados', '/perfil', '/perfil/nome', '/perfil/instalar', '/perfil/pix', '/perfil/excluir']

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

const UUID = '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'

// A tela de uma pessoa do racha: /rachas/<id>/pessoas/<pessoa>
const PERSON_PATH = new RegExp(`^/rachas/(${UUID})/pessoas/(${UUID})$`)

export function parsePersonPath(path: string): { id: string; memberId: string } | null {
  const match = PERSON_PATH.exec(path)
  return match ? { id: match[1], memberId: match[2] } : null
}

export function personPath(id: string, memberId: string): string {
  return `/rachas/${id}/pessoas/${memberId}`
}

// As configurações do racha (a engrenagem): /rachas/<id>/configuracoes
const SETTINGS_PATH = new RegExp(`^/rachas/(${UUID})/configuracoes$`)

export function parseSettingsPath(path: string): string | null {
  return SETTINGS_PATH.exec(path)?.[1] ?? null
}

export function settingsPath(id: string): string {
  return `/rachas/${id}/configuracoes`
}

// As perguntas frequentes do acerto, abertas pela engrenagem: /rachas/<id>/configuracoes/acerto
const SETTLE_HELP_PATH = new RegExp(`^/rachas/(${UUID})/configuracoes/acerto$`)

export function parseSettleHelpPath(path: string): string | null {
  return SETTLE_HELP_PATH.exec(path)?.[1] ?? null
}

export function settleHelpPath(id: string): string {
  return `/rachas/${id}/configuracoes/acerto`
}

// Os pagamentos de um racha: todos (/rachas/<id>/pagamentos), um pagamento
// (/rachas/<id>/pagamentos/<pagamento>) e o "Recebi" de uma dívida, de quem paga para quem
// recebe (/rachas/<id>/pagamentos/novo/<de>/<para>)
const PAYMENTS_PATH = new RegExp(`^/rachas/(${UUID})/pagamentos$`)
const PAYMENT_PATH = new RegExp(`^/rachas/(${UUID})/pagamentos/(${UUID})$`)
const RECEIVE_PATH = new RegExp(`^/rachas/(${UUID})/pagamentos/novo/(${UUID})/(${UUID})$`)

export function parsePaymentsPath(path: string): string | null {
  return PAYMENTS_PATH.exec(path)?.[1] ?? null
}

export function parsePaymentPath(path: string): { id: string; paymentId: string } | null {
  const match = PAYMENT_PATH.exec(path)
  return match ? { id: match[1], paymentId: match[2] } : null
}

export function parseReceivePath(path: string): { id: string; from: string; to: string } | null {
  const match = RECEIVE_PATH.exec(path)
  return match ? { id: match[1], from: match[2], to: match[3] } : null
}

export function paymentsPath(id: string): string {
  return `/rachas/${id}/pagamentos`
}

export function paymentPath(id: string, paymentId: string): string {
  return `/rachas/${id}/pagamentos/${paymentId}`
}

export function receivePath(id: string, from: string, to: string): string {
  return `/rachas/${id}/pagamentos/novo/${from}/${to}`
}

// A comanda aberta: anotar (/rachas/<id>/comanda/novo), mudar um pedido
// (/rachas/<id>/comanda/<pedido>) e fechar a conta (/rachas/<id>/comanda/fechar)
const ORDER_PATH = new RegExp(`^/rachas/(${UUID})/comanda/(novo|${UUID})$`)
const TAB_CLOSE_PATH = new RegExp(`^/rachas/(${UUID})/comanda/fechar$`)

export function parseOrderPath(path: string): { id: string; orderId: string | null } | null {
  const match = ORDER_PATH.exec(path)
  return match ? { id: match[1], orderId: match[2] === 'novo' ? null : match[2] } : null
}

export function parseTabClosePath(path: string): string | null {
  return TAB_CLOSE_PATH.exec(path)?.[1] ?? null
}

export function orderPath(id: string, orderId: string | null = null): string {
  return `/rachas/${id}/comanda/${orderId ?? 'novo'}`
}

export function tabClosePath(id: string): string {
  return `/rachas/${id}/comanda/fechar`
}

// O Pix de uma dívida, de quem paga para quem recebe: pagar, ou mostrar o seu Pix
// (/rachas/<id>/pix/<de>/<para>), e a chave Pix de quem não tem conta
// (/rachas/<id>/pessoas/<pessoa>/pix)
const PAY_PATH = new RegExp(`^/rachas/(${UUID})/pix/(${UUID})/(${UUID})$`)
const MEMBER_PIX_PATH = new RegExp(`^/rachas/(${UUID})/pessoas/(${UUID})/pix$`)

export function parsePayPath(path: string): { id: string; from: string; to: string } | null {
  const match = PAY_PATH.exec(path)
  return match ? { id: match[1], from: match[2], to: match[3] } : null
}

export function parseMemberPixPath(path: string): { id: string; memberId: string } | null {
  const match = MEMBER_PIX_PATH.exec(path)
  return match ? { id: match[1], memberId: match[2] } : null
}

export function payPath(id: string, from: string, to: string): string {
  return `/rachas/${id}/pix/${from}/${to}`
}

export function memberPixPath(id: string, memberId: string): string {
  return `/rachas/${id}/pessoas/${memberId}/pix`
}

// As contas de um racha: a conta nova (/rachas/<id>/contas/nova), uma conta
// (/rachas/<id>/contas/<conta>) e a edição (/rachas/<id>/contas/<conta>/editar)
const NEW_EXPENSE_PATH = new RegExp(`^/rachas/(${UUID})/contas/nova$`)
const EXPENSE_PATH = new RegExp(`^/rachas/(${UUID})/contas/(${UUID})(/editar)?$`)

export function parseNewExpensePath(path: string): string | null {
  return NEW_EXPENSE_PATH.exec(path)?.[1] ?? null
}

export function parseExpensePath(path: string): { id: string; expenseId: string; edit: boolean } | null {
  const match = EXPENSE_PATH.exec(path)
  return match ? { id: match[1], expenseId: match[2], edit: match[3] !== undefined } : null
}

export function newExpensePath(id: string): string {
  return `/rachas/${id}/contas/nova`
}

export function expensePath(id: string, expenseId: string, edit = false): string {
  return `/rachas/${id}/contas/${expenseId}${edit ? '/editar' : ''}`
}

// O convite: /c/<código do link>
const INVITE_PATH = /^\/c\/([A-Za-z0-9_-]{22})$/

export function parseInvitePath(path: string): string | null {
  return INVITE_PATH.exec(path)?.[1] ?? null
}

// O link de consulta: /r/<código do link>, que abre sem login
const VIEW_PATH = /^\/r\/([A-Za-z0-9_-]{22})$/

export function parseViewPath(path: string): string | null {
  return VIEW_PATH.exec(path)?.[1] ?? null
}

function isAppPath(path: string): boolean {
  return (
    APP_PATHS.includes(path) ||
    newGroupKind(path) !== null ||
    parseGroupPath(path) !== null ||
    parsePersonPath(path) !== null ||
    parseSettingsPath(path) !== null ||
    parseSettleHelpPath(path) !== null ||
    parsePaymentsPath(path) !== null ||
    parsePaymentPath(path) !== null ||
    parseReceivePath(path) !== null ||
    parseOrderPath(path) !== null ||
    parsePayPath(path) !== null ||
    parseMemberPixPath(path) !== null ||
    parseTabClosePath(path) !== null ||
    parseNewExpensePath(path) !== null ||
    parseExpensePath(path) !== null
  )
}

// Para onde a pessoa deve ir, ou null se pode ficar onde está:
// - quem não entrou só vê as telas de entrar e, no navegador, a página inicial em /; o app
//   instalado (standalone) abre direto na tela de entrar;
// - quem entrou não volta para elas e, sem nome, primeiro diz como quer aparecer;
// - o link do e-mail, o convite, a privacidade e os termos abrem para todos (o convite, também
//   para quem ainda não disse o nome: a pessoa escolhe ou digita o nome dela no próprio convite;
//   os termos e a privacidade, porque a frase do primeiro nome leva até eles).
export function redirectFor(session: SessionState, path: string, standalone = false): string | null {
  if (session.status === 'loading' || session.status === 'unavailable' || path === '/entrar/link') return null
  if (parseInvitePath(path) !== null || parseViewPath(path) !== null || isLegalPath(path)) return null
  if (session.status === 'anonymous') {
    if (SIGN_IN_PATHS.includes(path) || (path === '/' && !standalone)) return null
    return '/entrar'
  }
  if (SIGN_IN_PATHS.includes(path) || !isAppPath(path)) return '/'
  if (!session.user.name && path !== '/perfil/nome') return '/perfil/nome'
  return null
}

export function normalizePath(path: string): string {
  return path.length > 1 ? path.replace(/\/+$/, '') : path
}
