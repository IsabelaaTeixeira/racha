import type { Group } from '../api/groups.ts'
import { orderName, type TabOrder } from '../api/tab.ts'
import { formatMoney, sharedItemText } from '../money.ts'
import { inlineName, joinNames } from './members.ts'

// Os textos da comanda aberta que mais de uma tela usa

// Como o pedido se divide (o texto do protótipo): "R$ 15,00 pra cada um dos 3."
export function splitText(group: Group, amount: number | null, consumers: string[]): string {
  if (consumers.length === 0) return 'Toque em quem pediu. Pedido de mais de uma pessoa é dividido entre elas.'
  if (amount === null || amount <= 0) return ''
  if (consumers.length === 1) return `Tudo pra ${inlineName(group, consumers[0])}.`
  return sharedItemText(amount, consumers.length)
}

// Os pedidos que ficaram na comanda porque alguém anotou enquanto você fechava a conta
export function leftText(orders: TabOrder[], positionOf: (order: TabOrder) => number): string {
  if (orders.length === 0) return ''
  const names = joinNames(orders.map((o) => `${orderName(o, positionOf(o))} (${formatMoney(o.amount)})`))
  return orders.length === 1
    ? ` Chegou um pedido enquanto você fechava: ${names}. Ele ficou na comanda.`
    : ` Chegaram ${orders.length} pedidos enquanto você fechava: ${names}. Eles ficaram na comanda.`
}
