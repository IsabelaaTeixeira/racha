import type { Expense, ExpenseRequest, PaymentInput, SplitInput, SplitMethod } from '../api/expenses.ts'
import type { Group } from '../api/groups.ts'
import { orderName, type Tab } from '../api/tab.ts'
import { centsOrder } from '../groups/members.ts'
import {
  DEFAULT_SERVICE_FEE,
  distribute,
  formatMoney,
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

export type DraftMethod = SplitMethod

// Quem pagou: o id de uma pessoa, "several" (mais de uma) ou "each" (cada um no caixa)
export type Payer = string

// Um item da conta (por itens): o nome, o valor digitado e quem consumiu
export type ItemRow = { key: string; description: string; value: string; consumers: string[] }

// Um item de quem, no misto, paga só o que consumiu
export type OwnRow = { key: string; description: string; value: string }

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
  items: ItemRow[]
  // No misto: quem marcou "paga só o que consumiu" e os itens de cada um. Desmarcar guarda os
  // itens, para marcar de novo sem perder nada; marcado e sem item, não consumiu nada.
  ownOn: string[]
  own: Record<string, OwnRow[]>
  description: string
  date: string
}

// Na ordem do protótipo
export const METHODS: ReadonlyArray<{ id: DraftMethod; title: string; hint: string }> = [
  { id: 'equal', title: 'Por igual', hint: 'Todo mundo paga o mesmo.' },
  { id: 'items', title: 'Por itens', hint: 'Cada um paga o que consumiu.' },
  { id: 'mixed', title: 'Misto', hint: 'Alguns pagam o que consumiram; o resto divide por igual.' },
  { id: 'amounts', title: 'Valores', hint: 'Você diz quanto cada um paga.' },
  { id: 'percentages', title: 'Porcentagem', hint: 'Cada um paga uma parte do total.' },
  { id: 'shares', title: 'Partes', hint: 'Ex.: um casal conta como 2.' },
]

export const MAX_PARTS = 99
export const MAX_ITEMS = 200
export const INVALID_MONEY = 'Confira os valores: use só números, como 45,50.'

// Uma chave para cada linha de item, para a lista não trocar os campos de lugar
let rows = 0
export function rowKey(): string {
  rows += 1
  return `linha-${rows}`
}

export function emptyItem(): ItemRow {
  return { key: rowKey(), description: '', value: '', consumers: [] }
}

export function emptyOwnItem(): OwnRow {
  return { key: rowKey(), description: '', value: '' }
}

// Uma linha toda em branco é ignorada
export function isBlank(row: { description: string; value: string }): boolean {
  return !row.description.trim() && !row.value.trim()
}

// Uma conta nova: no rápido, com a taxa de 10% ligada, o misto marcado (sem ninguém marcado,
// todo mundo divide por igual) e o nome do protótipo ("Comanda", depois "Conta 2"); no fixo,
// sem taxa e por igual. Quem lança é quem pagou, e todo mundo entra.
export function newDraft(group: Group, expenseCount: number, now: Date = new Date()): Draft {
  const quick = group.kind === 'quick'
  return {
    subtotal: '',
    feeOn: quick,
    fee: percentInput(DEFAULT_SERVICE_FEE),
    payer: group.you,
    paid: {},
    method: quick ? 'mixed' : 'equal',
    participants: group.members.map((m) => m.id),
    amounts: {},
    percentages: {},
    parts: {},
    items: [emptyItem()],
    ownOn: [],
    own: {},
    description: quick ? (expenseCount === 0 ? 'Comanda' : `Conta ${expenseCount + 1}`) : 'Despesa',
    date: localToday(now),
  }
}

// Fechar a conta da comanda (protótipo): o valor vem com a soma dos pedidos, e a divisão por itens
// já vem marcada com cada pedido (o nome, o valor e quem pediu). A taxa e quem pagou seguem a
// conta nova do Racha rápido.
export function draftFromTab(draft: Draft, tab: Tab): Draft {
  return {
    ...draft,
    subtotal: moneyInput(tab.total),
    method: 'items',
    items: tab.orders.map((order, index) => ({
      key: rowKey(),
      description: orderName(order, index),
      value: moneyInput(order.amount),
      consumers: [...order.consumers],
    })),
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
    method: split.method,
    participants: split.method === 'equal' ? (split.participants ?? everyone) : everyone,
    amounts: split.method === 'amounts' ? mapValues(split.amounts, moneyInput) : {},
    percentages: split.method === 'percentages' ? mapValues(split.percentages, percentInput) : {},
    // Quem não aparece nas partes salvas tinha 0 (ficou de fora)
    parts: split.method === 'shares' ? { ...Object.fromEntries(everyone.map((id) => [id, 0])), ...split.parts } : {},
    items:
      split.method === 'items' && split.items?.length
        ? split.items.map((item) => ({
            key: rowKey(),
            description: item.description ?? '',
            value: moneyInput(item.cents),
            consumers: item.consumers ?? [],
          }))
        : [emptyItem()],
    // No misto, quem não está na divisão pagou só o que consumiu (sem item, não consumiu nada)
    ownOn: split.method === 'mixed' ? everyone.filter((id) => !(split.division ?? []).includes(id)) : [],
    own:
      split.method === 'mixed'
        ? mapValues(split.ownItems, (list) =>
            list.map((item) => ({ key: rowKey(), description: item.description ?? '', value: moneyInput(item.cents) })),
          )
        : {},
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

// Como um valor se divide entre algumas pessoas, para mostrar enquanto digita: "R$ 32,00 pra
// cada um dos 3; Aline paga 1 centavo a mais." (names: como cada pessoa aparece no meio da frase)
export function splitHint(
  amount: number,
  ids: string[],
  group: Group,
  launcherId: string | null,
  names: (id: string) => string,
  empty: string,
): string {
  if (ids.length === 0) return empty
  if (ids.length === 1) return `Tudo pra ${names(ids[0])}.`
  const order = centsOrder(group, launcherId)
  const parts = distribute(amount, order.map((id) => (ids.includes(id) ? 1 : 0)))
  const base = Math.floor(amount / ids.length)
  const more = ids.filter((id) => parts[order.indexOf(id)] > base)
  let text = `${formatMoney(base)} pra cada um dos ${ids.length}`
  if (more.length > 0) {
    const list = more.map(names)
    const joined = list.length === 1 ? list[0] : `${list.slice(0, -1).join(', ')} e ${list[list.length - 1]}`
    text += `; ${joined} ${more.length === 1 ? 'paga' : 'pagam'} 1 centavo a mais`
  }
  return `${text}.`
}

// Por itens: quanto já foi anotado e o primeiro motivo de a conta ainda não fechar (os mesmos
// textos da API, no passo em que o erro nasce)
export function itemsCheck(draft: Draft): { sum: number; error: string | null } {
  const subtotal = subtotalOf(draft) ?? 0
  const filled = draft.items.map((row, index) => ({ row, index })).filter(({ row }) => !isBlank(row))
  let sum = 0
  let error: string | null = null
  for (const { row, index } of filled) {
    const name = row.description.trim() || `o item ${index + 1}`
    const cents = row.value.trim() ? parseMoney(row.value) : null
    if (cents !== null) sum += cents
    if (error) continue
    if (!row.value.trim() || cents === 0) error = `Falta o valor de ${name}.`
    else if (cents === null) error = INVALID_MONEY
    else if (row.consumers.length === 0) error = `Falta marcar quem consumiu ${name}.`
  }
  if (!error && filled.length > MAX_ITEMS) error = `A conta pode ter até ${MAX_ITEMS} itens.`
  if (!error && sum < subtotal) error = `Falta anotar ${formatMoney(subtotal - sum)} pra fechar a conta.`
  if (!error && sum > subtotal) error = `Os itens passam ${formatMoney(sum - subtotal)} do valor da conta.`
  return { sum, error }
}

// Misto: o consumo de quem paga só o que consumiu, o resto, quantas pessoas dividem o resto e o
// primeiro motivo de a conta ainda não fechar
export function mixedCheck(
  draft: Draft,
  group: Group,
): { own: Record<string, number>; rest: number; division: number; error: string | null } {
  const subtotal = subtotalOf(draft) ?? 0
  const own: Record<string, number> = {}
  let error: string | null = null
  let count = 0
  for (const id of draft.ownOn) {
    own[id] = 0
    for (const row of draft.own[id] ?? []) {
      if (isBlank(row)) continue
      count += 1
      const cents = row.value.trim() ? parseMoney(row.value) : null
      if (cents !== null) own[id] += cents
      if (error) continue
      if (!row.value.trim() || cents === 0) error = `Falta o valor de ${row.description.trim() || 'um item'}.`
      else if (cents === null) error = INVALID_MONEY
    }
  }
  const rest = subtotal - Object.values(own).reduce((a, b) => a + b, 0)
  const division = group.members.filter((m) => !draft.ownOn.includes(m.id)).length
  if (!error && count > MAX_ITEMS) error = `A conta pode ter até ${MAX_ITEMS} itens.`
  if (!error && rest < 0) error = `O que foi consumido passa ${formatMoney(-rest)} do valor da conta.`
  if (!error && rest > 0 && division === 0) error = `Sobram ${formatMoney(rest)} sem ninguém na divisão.`
  return { own, rest, division, error }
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
  if (method === 'items' && draft.items.length === 0) return { ...draft, method, items: [emptyItem()] }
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
    case 'items':
      return {
        method: 'items',
        items: draft.items
          .filter((row) => !isBlank(row))
          .map((row) => ({ description: row.description.trim(), cents: parseMoney(row.value) ?? 0, consumers: row.consumers })),
      }
    case 'mixed':
      return {
        method: 'mixed',
        ownItems: Object.fromEntries(
          draft.ownOn.map((id) => [
            id,
            (draft.own[id] ?? [])
              .filter((row) => !isBlank(row))
              .map((row) => ({ description: row.description.trim(), cents: parseMoney(row.value) ?? 0 })),
          ]),
        ),
        division: group.members.filter((m) => !draft.ownOn.includes(m.id)).map((m) => m.id),
      }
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
