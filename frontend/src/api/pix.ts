import { api } from './client.ts'

// As chaves Pix (M5). A chave volta sempre mascarada; a inteira só existe dentro do copia e cola.

export type PixKeyType = 'cpf' | 'phone' | 'email' | 'random'

// informedById: quem informou, se for a chave de quem não tem conta
export type PixKey = { type: PixKeyType; masked: string; informedById: string | null }

export const pixApi = {
  // Sem chave cadastrada, a API responde 204
  own: () => api<PixKey | undefined>('/api/me/pix'),
  // Trocar pede um login recente: com o login antigo, a API responde 403
  setOwn: (type: PixKeyType, value: string) => api<PixKey>('/api/me/pix', { method: 'PUT', body: { type, value } }),
  removeOwn: () => api<void>('/api/me/pix', { method: 'DELETE' }),
  member: (id: string, memberId: string) => api<PixKey | undefined>(memberPath(id, memberId)),
  setMember: (id: string, memberId: string, type: PixKeyType, value: string) =>
    api<PixKey>(memberPath(id, memberId), { method: 'PUT', body: { type, value, authorized: true } }),
  removeMember: (id: string, memberId: string) => api<void>(memberPath(id, memberId), { method: 'DELETE' }),
}

function memberPath(id: string, memberId: string): string {
  return `/api/groups/${encodeURIComponent(id)}/members/${encodeURIComponent(memberId)}/pix`
}

// Os tipos, na ordem da tela; a aleatória vem primeiro porque não expõe CPF, telefone nem e-mail
export const PIX_TYPES: ReadonlyArray<{ id: PixKeyType; label: string; placeholder: string; inputMode: 'text' | 'numeric' | 'tel' | 'email' }> = [
  { id: 'random', label: 'Chave aleatória', placeholder: 'Ex.: 123e4567-e12b-12d1-a456-426655440000', inputMode: 'text' },
  { id: 'cpf', label: 'CPF', placeholder: '000.000.000-00', inputMode: 'numeric' },
  { id: 'phone', label: 'Celular', placeholder: '(11) 98765-4321', inputMode: 'tel' },
  { id: 'email', label: 'E-mail', placeholder: 'voce@exemplo.com', inputMode: 'email' },
]
