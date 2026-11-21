import { api } from './client.ts'

// As contas de um racha (no Racha fixo, a tela diz "despesa"). Valores sempre em centavos.

export type SplitMethod = 'equal' | 'shares' | 'percentages' | 'amounts' | 'items' | 'mixed'
export type PaymentMethod = 'single' | 'several' | 'each'

// A forma de dividir, como foi digitada. Só os campos do método escolhido valem; as
// porcentagens vêm em centésimos de ponto (3333 = 33,33%).
export type SplitInput = {
  method: SplitMethod
  participants?: string[] | null
  parts?: Record<string, number> | null
  percentages?: Record<string, number> | null
  amounts?: Record<string, number> | null
  items?: { description: string | null; cents: number; consumers: string[] | null }[] | null
  ownItems?: Record<string, { description: string | null; cents: number }[]> | null
  division?: string[] | null
}

export type PaymentInput = { method: PaymentMethod; payer?: string | null; amounts?: Record<string, number> | null }

// A parte de uma pessoa: o que consumiu, a parte na taxa, o total, o que pagou e quantos
// centavos a mais recebeu dos que sobraram
export type Share = { memberId: string; consumption: number; fee: number; total: number; paid: number; extraCents: number }

export type Expense = {
  id: string
  description: string
  date: string
  subtotal: number
  serviceFeeBasisPoints: number
  fee: number
  total: number
  split: SplitInput
  payment: PaymentInput
  shares: Share[]
  createdById: string | null
  createdAt: string
  updatedAt: string
  version: number
  // Se você pode editar e apagar (quem lançou ou um admin)
  canEdit: boolean
  // Se a última mudança foi sua, até quando dá para desfazer
  undoUntil: string | null
}

export type ExpenseSummary = {
  id: string
  description: string
  date: string
  total: number
  createdById: string | null
  paymentMethod: PaymentMethod
  paidBy: string[]
  yourTotal: number
  version: number
}

export type ExpenseRequest = {
  description: string
  date: string
  subtotal: number
  serviceFeeBasisPoints: number
  split: SplitInput
  payment: PaymentInput
  version?: number
}

export type Preview = { subtotal: number; fee: number; total: number; shares: Share[] }

// O saldo de uma pessoa: positivo, ela recebe; negativo, ela deve
export type Balance = { memberId: string; paid: number; consumed: number; balance: number }

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}/expenses`
const one = (id: string, expenseId: string) => `${base(id)}/${encodeURIComponent(expenseId)}`

export const expensesApi = {
  list: (id: string) => api<ExpenseSummary[]>(base(id)),
  get: (id: string, expenseId: string) => api<Expense>(one(id, expenseId)),
  preview: (id: string, request: ExpenseRequest) => api<Preview>(`${base(id)}/preview`, { method: 'POST', body: request }),
  create: (id: string, request: ExpenseRequest) => api<Expense>(base(id), { method: 'POST', body: request }),
  update: (id: string, expenseId: string, request: ExpenseRequest) =>
    api<Expense>(one(id, expenseId), { method: 'PUT', body: request }),
  remove: (id: string, expenseId: string, version: number) =>
    api<{ version: number; undoUntil: string }>(`${one(id, expenseId)}?version=${version}`, { method: 'DELETE' }),
  // Desfazer o lançamento não devolve nada (a conta some); desfazer a edição ou o apagar devolve a conta
  undo: (id: string, expenseId: string, version: number) =>
    api<Expense | undefined>(`${one(id, expenseId)}/undo`, { method: 'POST', body: { version } }),
  balances: (id: string) => api<Balance[]>(`/api/groups/${encodeURIComponent(id)}/balances`),
}

// Os mesmos limites da API
export const DESCRIPTION_MAX_LENGTH = 60
