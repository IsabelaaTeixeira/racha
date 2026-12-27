import { api } from './client.ts'
import type { SettlementStatus } from './settlement.ts'

// Rachas: "quick" é o Racha rápido; "ongoing", o Racha fixo
export type GroupKind = 'quick' | 'ongoing'
// expenses: quantas contas o racha tem; yourBalance: o seu saldo nele (positivo, você recebe);
// status: aberto ou encerrado (os encerrados ficam em "Ver rachas encerrados")
export type GroupSummary = {
  id: string
  name: string
  kind: GroupKind
  people: number
  expenses: number
  yourBalance: number
  status: SettlementStatus
  // O total da comanda aberta, ou null sem comanda
  openTab?: number | null
}
export type Member = { id: string; name: string; hasAccount: boolean; isAdmin: boolean }
// you: a pessoa que a conta conectada é neste racha
export type Group = { id: string; name: string; kind: GroupKind; createdAt: string; you: string; members: Member[] }
export type HistoryEntry = { id: string; at: string; actorId: string | null; type: string; data: Record<string, unknown> }

// O que a página do convite mostra; groupId só vem para quem já está no racha
export type InvitePreview = { name: string; kind: GroupKind; people: { id: string; name: string }[]; groupId: string | null }
// Entrar pelo convite: o nome escolhido na lista, ou um nome novo ("Não estou na lista")
export type InviteChoice = { memberId: string } | { name: string }

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}`
const invite = (token: string) => `/api/invites/${encodeURIComponent(token)}`

export const groupsApi = {
  list: () => api<GroupSummary[]>('/api/groups'),
  create: (name: string, kind: GroupKind, people: string[]) =>
    api<Group>('/api/groups', { method: 'POST', body: { name, kind, people } }),
  get: (id: string) => api<Group>(base(id)),
  history: (id: string) => api<HistoryEntry[]>(`${base(id)}/history`),
  addMember: (id: string, name: string) => api<Member>(`${base(id)}/members`, { method: 'POST', body: { name } }),
  renameMember: (id: string, memberId: string, name: string) =>
    api<Member>(`${base(id)}/members/${encodeURIComponent(memberId)}`, { method: 'PATCH', body: { name } }),
  invite: (id: string) => api<{ url: string }>(`${base(id)}/invite`),
  renewInvite: (id: string) => api<{ url: string }>(`${base(id)}/invite`, { method: 'POST' }),
  grantAdmin: (id: string, memberId: string) =>
    api<void>(`${base(id)}/members/${encodeURIComponent(memberId)}/admin`, { method: 'POST' }),
  // Só a própria pessoa deixa de ser admin (ninguém tira a função de outra)
  leaveAdmin: (id: string, memberId: string) =>
    api<void>(`${base(id)}/members/${encodeURIComponent(memberId)}/admin`, { method: 'DELETE' }),
  // replaceLinks: o convite e o link de consulta que a pessoa conhece param de funcionar junto
  removeMember: (id: string, memberId: string, replaceLinks = false) =>
    api<void>(`${base(id)}/members/${encodeURIComponent(memberId)}${replaceLinks ? '?replaceLinks=true' : ''}`, { method: 'DELETE' }),
  leave: (id: string) => api<void>(`${base(id)}/leave`, { method: 'POST' }),
  remove: (id: string) => api<void>(base(id), { method: 'DELETE' }),
}

export const invitesApi = {
  preview: (token: string) => api<InvitePreview>(invite(token)),
  join: (token: string, choice: InviteChoice) =>
    api<{ groupId: string }>(`${invite(token)}/join`, { method: 'POST', body: choice }),
}

// Os mesmos limites da API
export const GROUP_NAME_MAX_LENGTH = 60
export const MAX_PEOPLE = 50

// O nome sem espaços nas pontas e com espaços simples, e a chave que não deixa haver duas "Aline"
export function cleanName(value: string): string {
  return value.trim().replace(/\s+/g, ' ')
}

export function nameKey(value: string): string {
  return cleanName(value).toLowerCase()
}

// A mesma mensagem da API para um nome que já está no racha
export function duplicateNameMessage(name: string): string {
  return `Já tem ${name} no racha. Use outro nome, como “${name} B.”.`
}

export const KIND_LABEL: Record<GroupKind, string> = { quick: 'Racha rápido', ongoing: 'Racha fixo' }
