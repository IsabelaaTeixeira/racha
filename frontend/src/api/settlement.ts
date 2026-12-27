import { api } from './client.ts'

// O acerto de um racha (M4): o saldo de cada pessoa, quem paga para quem e os pagamentos
// marcados. Valores sempre em centavos.

// open: aberto; settled: tudo pago (o Racha rápido se encerra sozinho); closedWithPending:
// encerrado por um admin com dívidas ainda em aberto. O Racha fixo fica sempre "open".
export type SettlementStatus = 'open' | 'settled' | 'closedWithPending'

// sent e received são os pagamentos que a pessoa fez e recebeu; balance já conta os dois
// (positivo, ela recebe; negativo, ela deve)
export type MemberBalance = { memberId: string; paid: number; consumed: number; sent: number; received: number; balance: number }

// merged: a simplificação juntou esta dívida (o "Por que esse valor?"); canMark: você pode
// marcar como pago (quem recebe, ou admin no lugar de quem não tem conta); receiverHasPix: quem
// recebe tem chave Pix; pix: o copia e cola, só para quem deve ou recebe esta dívida (M5);
// changedAt: quando a chave trocou, só nos 7 dias seguintes
export type DebtPix = { type: string; masked: string; informedById: string | null; payload: string; changedAt?: string | null }
export type Debt = {
  from: string
  to: string
  amount: number
  merged: boolean
  canMark: boolean
  receiverHasPix?: boolean
  pix?: DebtPix | null
}

// canDelete: você pode apagar (quem pode marcar pode apagar); undoUntil: se a última mudança
// foi sua, até quando dá para desfazer
export type Payment = {
  id: string
  from: string
  to: string
  amount: number
  recordedById: string | null
  recordedAt: string
  canDelete: boolean
  undoUntil: string | null
}

// pending: quanto falta acertar; closedAt só vem no encerrado com pendência; os pagamentos
// vêm do mais recente para o mais antigo
export type Settlement = {
  status: SettlementStatus
  simplifyDebts: boolean
  closedAt: string | null
  pending: number
  balances: MemberBalance[]
  debts: Debt[]
  payments: Payment[]
  canChangeSimplify: boolean
  canClose: boolean
}

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}`
const payment = (id: string, paymentId: string) => `${base(id)}/payments/${encodeURIComponent(paymentId)}`

export const settlementApi = {
  get: (id: string) => api<Settlement>(`${base(id)}/settlement`),
  record: (id: string, from: string, to: string, amount: number) =>
    api<Payment>(`${base(id)}/payments`, { method: 'POST', body: { from, to, amount } }),
  remove: (id: string, paymentId: string) => api<{ undoUntil: string }>(payment(id, paymentId), { method: 'DELETE' }),
  // Desfazer o marcar não devolve nada (o pagamento some); desfazer o apagar devolve o pagamento
  undo: (id: string, paymentId: string) => api<Payment | undefined>(`${payment(id, paymentId)}/undo`, { method: 'POST' }),
  setSimplify: (id: string, simplifyDebts: boolean) =>
    api<void>(`${base(id)}/settings`, { method: 'PATCH', body: { simplifyDebts } }),
  close: (id: string) => api<void>(`${base(id)}/close`, { method: 'POST' }),
}

// Quantos pagamentos o Resumo mostra; os outros ficam em "Ver todos os pagamentos"
export const RECENT_PAYMENTS = 5
