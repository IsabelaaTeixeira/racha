import type { Group } from '../api/groups.ts'
import { orderName, type TabOrder } from '../api/tab.ts'
import { distribute, formatMoney } from '../money.ts'
import { centsOrder, displayName, joinNames } from './members.ts'

// Os textos da comanda aberta que mais de uma tela usa

// Como o pedido se divide, com os centavos à vista (o texto do protótipo): "R$ 15,00 pra cada um dos 3."
export function splitText(group: Group, amount: number | null, consumers: string[]): string {
  if (consumers.length === 0) return 'Toque em quem pediu. Pedido de mais de uma pessoa é dividido entre elas.'
  if (amount === null || amount <= 0) return ''
  const inline = (id: string) => (id === group.you ? 'você' : displayName(group, id))
  // A mesma ordem dos centavos que sobram da conta: quem anota primeiro, depois a lista
  const order = centsOrder(group, group.you).filter((id) => consumers.includes(id))
  if (order.length === 1) return `Tudo pra ${inline(order[0])}.`
  const parts = distribute(amount, order.map(() => 1))
  const base = Math.floor(amount / order.length)
  const more = order.filter((_, i) => parts[i] > base).map(inline)
  const extra = more.length ? `; ${joinNames(more)} ${more.length === 1 ? 'paga' : 'pagam'} 1 centavo a mais` : ''
  return `${formatMoney(base)} pra cada um dos ${order.length}${extra}.`
}


// Os pedidos que ficaram na comanda porque alguém anotou enquanto você fechava a conta
export function leftText(orders: TabOrder[], positionOf: (order: TabOrder) => number): string {
  if (orders.length === 0) return ''
  const names = joinNames(orders.map((o) => `${orderName(o, positionOf(o))} (${formatMoney(o.amount)})`))
  return orders.length === 1
    ? ` Chegou um pedido enquanto você fechava: ${names}. Ele ficou na comanda.`
    : ` Chegaram ${orders.length} pedidos enquanto você fechava: ${names}. Eles ficaram na comanda.`
}
