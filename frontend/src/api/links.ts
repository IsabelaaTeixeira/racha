import { api } from './client.ts'

// O link de consulta (M5): só de leitura, para quem não tem conta ver quanto deve e pagar

// expiresAt: até quando vale (null enquanto o Racha rápido está aberto)
export type GroupLink = { url: string; enabled: boolean; expiresAt: string | null; expired: boolean; canChange: boolean; canRenew: boolean }

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}/link`

export const linksApi = {
  get: (id: string) => api<GroupLink>(base(id)),
  setEnabled: (id: string, enabled: boolean) => api<void>(base(id), { method: 'PATCH', body: { enabled } }),
  renew: (id: string) => api<GroupLink>(`${base(id)}/renew`, { method: 'POST' }),
}
