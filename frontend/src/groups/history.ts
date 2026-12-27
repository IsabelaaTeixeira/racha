import type { Group, HistoryEntry } from '../api/groups.ts'
import { formatMoney, formatPercent } from '../money.ts'
import { joinNames } from './members.ts'

// O texto de uma linha do histórico. A API guarda o tipo e os dados do que aconteceu (com os
// nomes da época); quem fez aparece com o nome de agora, ou "Você". Tipos que este site ainda
// não conhece ficam de fora (null), em vez de aparecerem quebrados.
export function describeEvent(entry: HistoryEntry, group: Group): string | null {
  const text = describe(entry, group)
  // Um nome que termina em ponto ("Lia M.") não ganha um segundo ponto no fim da frase
  return text === null ? null : text.replace(/\.\.$/, '.')
}

function describe(entry: HistoryEntry, group: Group): string | null {
  const nameOf = (memberId: string | null) => group.members.find((m) => m.id === memberId)?.name ?? 'Alguém'
  const actor = entry.actorId === group.you ? 'Você' : nameOf(entry.actorId)
  const text = (key: string) => {
    const value = entry.data[key]
    return typeof value === 'string' ? value : ''
  }
  const money = (key: string) => {
    const value = entry.data[key]
    return typeof value === 'number' ? formatMoney(value) : ''
  }

  switch (entry.type) {
    case 'created':
      return `${actor} criou o racha.`
    case 'member_added':
      return `${actor} adicionou ${text('name')}.`
    case 'member_renamed':
      if (entry.data.memberId === entry.actorId) {
        return entry.actorId === group.you
          ? `Você mudou o seu nome no racha para ${text('to')}.`
          : `${text('from')} mudou o nome no racha para ${text('to')}.`
      }
      return `${actor} corrigiu o nome de ${text('from')} para ${text('to')}.`
    case 'invite_renewed':
      return `${actor} gerou um link de convite novo. O antigo parou de funcionar.`
    case 'member_claimed': {
      // Quem assumiu: o nome da conta (do perfil) e o nome que já estava no racha
      if (entry.actorId === group.you) return `Você entrou pelo convite e assumiu o nome ${text('name')}.`
      const account = text('account')
      return account && account.toLowerCase() !== text('name').toLowerCase()
        ? `${account} entrou pelo convite e assumiu o nome ${text('name')}.`
        : `${text('name')} entrou pelo convite e assumiu o próprio nome.`
    }
    case 'member_joined':
      return entry.actorId === group.you ? 'Você entrou pelo convite.' : `${text('name')} entrou pelo convite.`
    case 'admin_granted': {
      const you = entry.data.memberId === group.you
      // Sozinho: o último admin saiu (ou o racha estava sem admin) e a função passou
      if (entry.data.automatic === true) return you ? 'Você virou admin.' : `${text('name')} virou admin.`
      return `${actor} tornou ${you ? 'você' : text('name')} admin.`
    }
    case 'admin_left':
      return `${actor} deixou de ser admin.`
    case 'member_removed': {
      const account = text('account')
      return account && account.toLowerCase() !== text('name').toLowerCase()
        ? `${actor} tirou ${account} do racha. O nome ${text('name')} continua, sem conta.`
        : `${actor} tirou ${text('name')} do racha. O nome continua, sem conta.`
    }
    case 'member_deleted':
      return `${actor} tirou ${text('name')} do racha.`
    case 'member_left':
      return entry.actorId === group.you ? 'Você saiu do racha.' : `${text('name')} saiu do racha.`
    case 'expense_added':
      return `${actor} lançou ${text('description')} (${money('total')}).`
    case 'expense_changed': {
      const changes = describeChanges(entry.data.changes)
      return changes ? `${actor} mudou ${text('description')}: ${changes}.` : `${actor} mudou ${text('description')}.`
    }
    case 'expense_deleted':
      return `${actor} apagou ${text('description')} (${money('total')}).`
    case 'expense_undone':
      if (text('undone') === 'added') return `${actor} desfez o lançamento de ${text('description')}.`
      if (text('undone') === 'deleted') return `${actor} desfez: ${text('description')} voltou.`
      return `${actor} desfez a mudança em ${text('description')}.`
    case 'payment_recorded': {
      // Quem recebe marca; o "pra" só aparece quando um admin marcou no lugar de quem não tem conta
      const to = entry.data.toId === entry.actorId ? '' : ` pra ${entry.data.toId === group.you ? 'você' : text('to')}`
      return `${actor} marcou que ${entry.data.fromId === group.you ? 'você' : text('from')} pagou ${money('amount')}${to}.`
    }
    case 'payment_deleted':
      return `${actor} apagou o ${paymentPhrase(entry, group)} (${money('amount')}).`
    case 'payment_undone':
      if (text('undone') === 'added') return `${actor} desfez a marcação do ${paymentPhrase(entry, group)} (${money('amount')}).`
      return `${actor} desfez: o ${paymentPhrase(entry, group)} (${money('amount')}) voltou.`
    case 'simplify_changed':
      return entry.data.enabled === true
        ? `${actor} ligou a simplificação das dívidas.`
        : `${actor} desligou a simplificação das dívidas.`
    case 'closed':
      return `${actor} encerrou o racha com ${money('pending')} pendente.`
    case 'pix_informed':
      return `${actor} informou a chave Pix de ${text('name')}.`
    case 'pix_removed':
      return `${actor} apagou a chave Pix de ${text('name')}.`
    case 'link_toggled':
      return entry.data.enabled === true ? `${actor} ligou o link de consulta.` : `${actor} desligou o link de consulta.`
    case 'link_renewed':
      return `${actor} renovou o link de consulta por mais 30 dias.`
    case 'link_replaced':
      return `${actor} gerou um link de consulta novo. O antigo parou de funcionar.`
    case 'tab_opened':
      return `${actor} abriu a comanda.`
    case 'order_added':
      return `${actor} anotou ${text('description') || 'um pedido'} (${money('amount')}).`
    case 'order_changed': {
      const changes = describeOrderChanges(entry.data.changes)
      const name = text('description') || 'um pedido'
      return changes ? `${actor} mudou ${name}: ${changes}.` : `${actor} mudou ${name}.`
    }
    case 'order_removed':
      return `${actor} tirou ${text('description') || 'um pedido'} da comanda (${money('amount')}).`
    case 'order_undone': {
      const name = text('description') || 'um pedido'
      if (text('undone') === 'added') return `${actor} desfez a anotação de ${name}.`
      if (text('undone') === 'deleted') return `${actor} desfez: ${name} voltou para a comanda.`
      return `${actor} desfez a mudança em ${name}.`
    }
    case 'tab_closed': {
      const orders = typeof entry.data.orders === 'number' ? entry.data.orders : 0
      const turned = orders === 1 ? '1 pedido virou' : `${orders} pedidos viraram`
      return `${actor} fechou a comanda: ${turned} a conta ${text('description')} (${money('total')}).`
    }
    default:
      return null
  }
}

// O que mudou num pedido: "R$ 45,00 → R$ 50,00; agora se chama Balde grande; agora de Aline e Bia"
function describeOrderChanges(changes: unknown): string {
  if (!Array.isArray(changes)) return ''
  const parts: string[] = []
  for (const change of changes as Record<string, unknown>[]) {
    const { field, from, to } = change
    if (field === 'amount' && typeof from === 'number' && typeof to === 'number') parts.push(`${formatMoney(from)} → ${formatMoney(to)}`)
    else if (field === 'description') parts.push(typeof to === 'string' && to ? `agora se chama ${to}` : 'agora sem nome')
    else if (field === 'consumers' && Array.isArray(to)) parts.push(`agora de ${joinNames(to.filter((n): n is string => typeof n === 'string'))}`)
  }
  return parts.join('; ')
}

// "pagamento de Diego", "seu pagamento" ou, quando quem mexeu não é quem recebeu,
// "pagamento de Diego pra Aline"
function paymentPhrase(entry: HistoryEntry, group: Group): string {
  const name = (key: string) => (typeof entry.data[key] === 'string' ? (entry.data[key] as string) : '')
  const from = entry.data.fromId === group.you ? 'seu pagamento' : `pagamento de ${name('from')}`
  if (entry.data.toId === entry.actorId) return from
  return `${from} pra ${entry.data.toId === group.you ? 'você' : name('to')}`
}

const METHOD_TEXT: Record<string, string> = {
  equal: 'por igual',
  shares: 'por partes',
  percentages: 'por porcentagem',
  amounts: 'por valores',
  items: 'por itens',
  mixed: 'no misto',
}

// O que mudou numa conta, campo a campo, numa linha só (decisão de 20/11/2026: sem os valores
// de cada pessoa). Ex.: "R$ 1.200,00 → R$ 1.250,00; agora por partes"
function describeChanges(changes: unknown): string {
  if (!Array.isArray(changes)) return ''
  const parts: string[] = []
  for (const change of changes as Record<string, unknown>[]) {
    const { field, from, to } = change
    if (field === 'description' && typeof to === 'string') parts.push(`agora se chama ${to}`)
    else if (field === 'date' && typeof to === 'string') parts.push(`agora é de ${to.slice(8, 10)}/${to.slice(5, 7)}`)
    else if (field === 'total' && typeof from === 'number' && typeof to === 'number') parts.push(`${formatMoney(from)} → ${formatMoney(to)}`)
    else if (field === 'serviceFee' && typeof from === 'number' && typeof to === 'number') {
      if (to === 0) parts.push('agora sem taxa')
      else if (from === 0) parts.push(`agora com taxa de ${formatPercent(to)}`)
      else parts.push(`taxa de ${formatPercent(from)} → ${formatPercent(to)}`)
    } else if (field === 'split' && typeof to === 'string') {
      parts.push(from === to ? 'a divisão mudou' : `agora ${METHOD_TEXT[to] ?? 'dividida de outro jeito'}`)
    } else if (field === 'payment') {
      const payers = Array.isArray(change.payers) ? change.payers.filter((p): p is string => typeof p === 'string') : []
      if (change.method === 'each') parts.push('agora cada um pagou a sua parte')
      else if (payers.length > 0) parts.push(`agora pago por ${joinNames(payers)}`)
    }
  }
  return parts.join('; ')
}

// Quantos dias se passaram, no fuso do aparelho (de ontem à noite para hoje cedo já é 1)
function daysSince(at: string, now: Date): number {
  const startOf = (date: Date) => new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime()
  return Math.round((startOf(now) - startOf(new Date(at))) / 86_400_000)
}

// "hoje", "ontem" ou o dia e o mês (20/11), no fuso do aparelho
export function dayLabel(at: string, now: Date = new Date()): string {
  const days = daysSince(at, now)
  if (days === 0) return 'hoje'
  if (days === 1) return 'ontem'
  return new Date(at).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })
}

// Há quanto tempo algo recente aconteceu, para uma frase: "hoje", "ontem" ou "há 2 dias"
export function agoLabel(at: string, now: Date = new Date()): string {
  const days = daysSince(at, now)
  if (days <= 0) return 'hoje'
  return days === 1 ? 'ontem' : `há ${days} dias`
}

// Quando algo aconteceu, para uma frase: "hoje, às 22:10", "ontem, às 09:05" ou "em 20/11, às 22:10"
export function momentLabel(at: string, now: Date = new Date()): string {
  const day = dayLabel(at, now)
  const time = new Date(at).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })
  return `${day === 'hoje' || day === 'ontem' ? day : `em ${day}`}, às ${time}`
}
