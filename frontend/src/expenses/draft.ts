import type { Expense, ExpenseRequest, PaymentInput, SplitInput, SplitMethod } from '../api/expenses.ts'
import type { Group } from '../api/groups.ts'
import { centsOrder } from '../groups/members.ts'
import {
  DEFAULT_SERVICE_FEE,
  distribute,
  localToday,
  MAX_SERVICE_FEE,
  MAX_SUBTOTAL,
  moneyInput,
  parseMoney,
  parsePercent,
  percentInput,
  serviceFee,
} from '../money.ts'

// O rascunho de uma conta enquanto a pessoa passa pelos passos. Os valores ficam como foram
// digitados ("196,00"); viram centavos só para conferir e para mandar à API.

// As formas de dividir que as telas já fazem (por itens e misto chegam depois)
export type DraftMethod = 'equal' | 'amounts' | 'percentages' | 'shares'

// Quem pagou: o id de uma pessoa, "several" (mais de uma) ou "each" (cada um no caixa)
export type Payer = string

export type Draft = {
  subtotal: string
  feeOn: boolean
  fee: string
  payer: Payer
  paid: Record<string, string>
  method: DraftMethod
  participants: string[]
  amounts: Record<string, string>
  percentages: Record<string, string>
  parts: Record<string, number>
  description: string
  date: string
}

export const METHODS: ReadonlyArray<{ id: DraftMethod; title: string; hint: string }> = [
  { id: 'equal', title: 'Por igual', hint: 'Todo mundo paga o mesmo.' },
  { id: 'amounts', title: 'Valores', hint: 'Você diz quanto cada um paga.' },
  { id: 'percentages', title: 'Porcentagem', hint: 'Cada um paga uma parte do total.' },
  { id: 'shares', title: 'Partes', hint: 'Ex.: um casal conta como 2.' },
]

export const MAX_PARTS = 99

// Se a tela de editar sabe refazer o fluxo desta conta
export function canEditHere(method: SplitMethod): method is DraftMethod {
  return METHODS.some((m) => m.id === method)
}

// Uma conta nova: no rápido, com a taxa de 10% ligada e o nome do protótipo ("Comanda",
// depois "Conta 2"); no fixo, sem taxa. Quem lança é quem pagou, e todo mundo entra.
export function newDraft(group: Group, expenseCount: number, now: Date = new Date()): Draft {
  const quick = group.kind === 'quick'
  return {
    subtotal: '',
    feeOn: quick,
    fee: percentInput(DEFAULT_SERVICE_FEE),
    payer: group.you,
    paid: {},
    method: 'equal',
    participants: group.members.map((m) => m.id),
    amounts: {},
    percentages: {},
    parts: {},
    description: quick ? (expenseCount === 0 ? 'Comanda' : `Conta ${expenseCount + 1}`) : 'Despesa',
    date: localToday(now),
  }
}

function mapValues<T, U>(values: Record<string, T> | null | undefined, map: (value: T) => U): Record<string, U> {
  return Object.fromEntries(Object.entries(values ?? {}).map(([key, value]) => [key, map(value)]))
}

// Uma conta salva, de volta a rascunho, para editar com tudo preenchido
export function draftFrom(expense: Expense, group: Group): Draft {
  const { split, payment } = expense
  const fee = expense.serviceFeeBasisPoints
  const everyone = group.members.map((m) => m.id)
  return {
    subtotal: moneyInput(expense.subtotal),
    feeOn: fee > 0,
    fee: percentInput(fee > 0 ? fee : DEFAULT_SERVICE_FEE),
    payer: payment.method === 'single' ? (payment.payer ?? group.you) : payment.method,
    paid: payment.method === 'several' ? mapValues(payment.amounts, moneyInput) : {},
    method: canEditHere(split.method) ? split.method : 'equal',
    participants: split.method === 'equal' ? (split.participants ?? everyone) : everyone,
    amounts: split.method === 'amounts' ? mapValues(split.amounts, moneyInput) : {},
    percentages: split.method === 'percentages' ? mapValues(split.percentages, percentInput) : {},
    // Quem não aparece nas partes salvas tinha 0 (ficou de fora)
    parts: split.method === 'shares' ? { ...Object.fromEntries(everyone.map((id) => [id, 0])), ...split.parts } : {},
    description: expense.description,
    date: expense.date,
  }
}

// O valor da conta em centavos, ou null se não for um valor válido
export function subtotalOf(draft: Draft): number | null {
  const cents = parseMoney(draft.subtotal)
  return cents !== null && cents > 0 && cents <= MAX_SUBTOTAL ? cents : null
}

// A taxa em centésimos de ponto (0 se desligada), ou null se a porcentagem digitada não vale
export function feeOf(draft: Draft): number | null {
  if (!draft.feeOn) return 0
  const basisPoints = parsePercent(draft.fee)
  return basisPoints !== null && basisPoints <= MAX_SERVICE_FEE ? basisPoints : null
}

// O total com a taxa, arredondada como na API
export function totalOf(draft: Draft): number {
  const subtotal = subtotalOf(draft) ?? 0
  return subtotal + serviceFee(subtotal, feeOf(draft) ?? 0)
}

// Quantas partes cada pessoa tem (quem ainda não mexeu, 1)
export function partsOf(draft: Draft, memberId: string): number {
  return draft.parts[memberId] ?? 1
}

// A soma de valores digitados por pessoa; invalid: algum não é um valor
export function sumMoney(values: Record<string, string>): { sum: number; invalid: boolean } {
  let sum = 0
  let invalid = false
  for (const text of Object.values(values)) {
    if (!text.trim()) continue
    const cents = parseMoney(text)
    if (cents === null) invalid = true
    else sum += cents
  }
  return { sum, invalid }
}

// A soma das porcentagens digitadas, em centésimos de ponto
export function sumPercent(values: Record<string, string>): { sum: number; invalid: boolean } {
  let sum = 0
  let invalid = false
  for (const text of Object.values(values)) {
    if (!text.trim()) continue
    const basisPoints = parsePercent(text)
    if (basisPoints === null) invalid = true
    else sum += basisPoints
  }
  return { sum, invalid }
}

// Quanto cada pessoa consome do valor da conta (sem a taxa), para mostrar enquanto digita
export function consumptionPreview(draft: Draft, group: Group, launcherId: string | null): Record<string, number> {
  const order = centsOrder(group, launcherId)
  const subtotal = subtotalOf(draft) ?? 0
  const weight = (id: string) =>
    draft.method === 'equal' ? (draft.participants.includes(id) ? 1 : 0) : draft.method === 'shares' ? partsOf(draft, id) : 0
  const parts = distribute(subtotal, order.map(weight))
  return Object.fromEntries(order.map((id, i) => [id, parts[i]]))
}

// Ao escolher valores ou porcentagem pela primeira vez, os campos já vêm divididos por igual
export function prefill(draft: Draft, method: DraftMethod, group: Group, launcherId: string | null): Draft {
  const order = centsOrder(group, launcherId)
  const even = (amount: number) => distribute(amount, order.map(() => 1))
  if (method === 'amounts' && Object.keys(draft.amounts).length === 0 && subtotalOf(draft)) {
    const parts = even(subtotalOf(draft)!)
    return { ...draft, method, amounts: Object.fromEntries(order.map((id, i) => [id, moneyInput(parts[i])])) }
  }
  if (method === 'percentages' && Object.keys(draft.percentages).length === 0) {
    const parts = even(10_000)
    return { ...draft, method, percentages: Object.fromEntries(order.map((id, i) => [id, percentInput(parts[i])])) }
  }
  return { ...draft, method }
}

function centsMap(values: Record<string, string>): Record<string, number> {
  const result: Record<string, number> = {}
  for (const [id, text] of Object.entries(values)) {
    const cents = parseMoney(text)
    if (cents) result[id] = cents
  }
  return result
}

function percentMap(values: Record<string, string>): Record<string, number> {
  const result: Record<string, number> = {}
  for (const [id, text] of Object.entries(values)) {
    const basisPoints = parsePercent(text)
    if (basisPoints) result[id] = basisPoints
  }
  return result
}

export function splitOf(draft: Draft, group: Group): SplitInput {
  switch (draft.method) {
    case 'equal':
      return { method: 'equal', participants: draft.participants }
    case 'amounts':
      return { method: 'amounts', amounts: centsMap(draft.amounts) }
    case 'percentages':
      return { method: 'percentages', percentages: percentMap(draft.percentages) }
    case 'shares':
      return { method: 'shares', parts: Object.fromEntries(group.members.map((m) => [m.id, partsOf(draft, m.id)])) }
  }
}

export function paymentOf(draft: Draft): PaymentInput {
  if (draft.payer === 'several') return { method: 'several', amounts: centsMap(draft.paid) }
  if (draft.payer === 'each') return { method: 'each' }
  return { method: 'single', payer: draft.payer }
}

// O pedido para a API (a prévia, lançar ou editar)
export function requestOf(draft: Draft, group: Group, version?: number): ExpenseRequest {
  return {
    description: draft.description.trim(),
    date: draft.date,
    subtotal: subtotalOf(draft) ?? 0,
    serviceFeeBasisPoints: feeOf(draft) ?? 0,
    split: splitOf(draft, group),
    payment: paymentOf(draft),
    ...(version === undefined ? {} : { version }),
  }
}
