import { api } from './client.ts'
import type { Expense, ExpenseRequest } from './expenses.ts'

// A comanda aberta do Racha rápido: os pedidos anotados durante a noite. Valores em centavos.

// description: "O que chegou?" (sem nome, o site mostra "Pedido 3"); consumers: quem pediu;
// undoUntil: se a última mudança foi sua, até quando dá para desfazer
export type TabOrder = {
  id: string
  description: string | null
  amount: number
  consumers: string[]
  createdById: string | null
  createdAt: string
  version: number
  undoUntil: string | null
}

export type Tab = { orders: TabOrder[]; total: number }

// O que vai para anotar ou mudar um pedido
export type OrderRequest = { description: string; amount: number; consumers: string[]; version?: number }

// Fechar a conta devolve a conta lançada e os pedidos anotados enquanto a pessoa fechava (que
// ficaram na comanda)
export type TabClose = { expense: Expense; left: TabOrder[] }

const base = (id: string) => `/api/groups/${encodeURIComponent(id)}/tab`
const order = (id: string, orderId: string) => `${base(id)}/orders/${encodeURIComponent(orderId)}`

export const tabApi = {
  get: (id: string) => api<Tab>(base(id)),
  add: (id: string, request: OrderRequest) => api<TabOrder>(`${base(id)}/orders`, { method: 'POST', body: request }),
  update: (id: string, orderId: string, request: OrderRequest) => api<TabOrder>(order(id, orderId), { method: 'PUT', body: request }),
  remove: (id: string, orderId: string, version: number) =>
    api<{ version: number; undoUntil: string }>(`${order(id, orderId)}?version=${version}`, { method: 'DELETE' }),
  // Desfazer o anotar não devolve nada (o pedido some); desfazer a mudança ou o tirar devolve o pedido
  undo: (id: string, orderId: string, version: number) =>
    api<TabOrder | undefined>(`${order(id, orderId)}/undo`, { method: 'POST', body: { version } }),
  close: (id: string, expense: ExpenseRequest, orders: TabOrder[]) =>
    api<TabClose>(`${base(id)}/close`, {
      method: 'POST',
      body: { expense, orders: orders.map((o) => ({ id: o.id, version: o.version })) },
    }),
}

// Os mesmos limites da API
export const ORDER_DESCRIPTION_MAX_LENGTH = 60
export const MAX_ORDERS = 200

// A comanda se atualiza sozinha a cada 15 segundos com a tela aberta (escolha de 03/12/2026)
export const TAB_REFRESH_MS = 15_000

// Como um pedido aparece: o nome, ou "Pedido 3" (a posição na comanda) se ficou sem nome
export function orderName(order: TabOrder, position: number): string {
  return order.description ?? `Pedido ${position + 1}`
}
