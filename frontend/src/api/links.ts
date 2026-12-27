import { api } from './client.ts'

// O link de consulta (M5): só de leitura, para quem não tem conta ver quanto deve e pagar

// expiresAt: até quando vale (null enquanto o Racha rápido está aberto)
export type GroupLink = { url: string; enabled: boolean; expiresAt: string | null; expired: boolean; canChange: boolean; canRenew: boolean }

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}/link`

export const linksApi = {
  get: (id: string) => api<GroupLink>(base(id)),
  setEnabled: (id: string, enabled: boolean) => api<void>(base(id), { method: 'PATCH', body: { enabled } }),
  renew: (id: string) => api<GroupLink>(`${base(id)}/renew`, { method: 'POST' }),
  // Gera outro link, e o antigo para de funcionar
  replace: (id: string) => api<GroupLink>(`${base(id)}/replace`, { method: 'POST' }),
}

// O que o link mostra, sem login (os valores em centavos)
export type LinkView = {
  name: string
  kind: 'quick' | 'ongoing'
  status: 'open' | 'settled' | 'closedWithPending'
  expiresAt: string | null
  pending: number
  people: { id: string; name: string }[]
  debts: { from: string; to: string; amount: number; receiverHasPix: boolean }[]
  payments: { from: string; to: string; amount: number }[]
  tab: { orders: { description: string | null; amount: number; consumers: string[] }[]; total: number; openedById: string | null } | null
}

// O Pix das dívidas de uma pessoa (o "Quem é você?"); changedAt: quando a chave de quem recebe
// trocou, só nos 7 dias seguintes
export type LinkPix = { to: string; amount: number; type: string; masked: string; payload: string; changedAt?: string | null }

const open = (token: string) => `/api/links/${encodeURIComponent(token)}`

export const viewApi = {
  get: (token: string) => api<LinkView>(open(token)),
  pix: (token: string, memberId: string) => api<LinkPix[]>(`${open(token)}/pix/${encodeURIComponent(memberId)}`),
}
