import { api } from './client.ts'

// Rachas: "quick" é o Racha rápido; "ongoing", o Racha fixo
export type GroupKind = 'quick' | 'ongoing'
export type GroupSummary = { id: string; name: string; kind: GroupKind; people: number }
export type Member = { id: string; name: string; hasAccount: boolean; isAdmin: boolean }
// you: a pessoa que a conta conectada é neste racha
export type Group = { id: string; name: string; kind: GroupKind; createdAt: string; you: string; members: Member[] }
export type HistoryEntry = { id: string; at: string; actorId: string | null; type: string; data: Record<string, unknown> }

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}`

export const groupsApi = {
  list: () => api<GroupSummary[]>('/api/groups'),
  create: (name: string, kind: GroupKind, people: string[]) =>
    api<Group>('/api/groups', { method: 'POST', body: { name, kind, people } }),
  get: (id: string) => api<Group>(base(id)),
  history: (id: string) => api<HistoryEntry[]>(`${base(id)}/history`),
  addMember: (id: string, name: string) => api<Member>(`${base(id)}/members`, { method: 'POST', body: { name } }),
  renameMember: (id: string, memberId: string, name: string) =>
    api<Member>(`${base(id)}/members/${encodeURIComponent(memberId)}`, { method: 'PATCH', body: { name } }),
}

// Os mesmos limites da API
export const GROUP_NAME_MAX_LENGTH = 60
export const MAX_PEOPLE = 50

// O nome sem espaços nas pontas e com espaços simples, e a chave que não deixa haver duas "Ana"
export function cleanName(value: string): string {
  return value.trim().replace(/\s+/g, ' ')
}

export function nameKey(value: string): string {
  return cleanName(value).toLowerCase()
}

export const KIND_LABEL: Record<GroupKind, string> = { quick: 'Racha rápido', ongoing: 'Racha fixo' }
