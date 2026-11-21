import type { Group, HistoryEntry } from '../api/groups.ts'
import { formatMoney, formatPercent } from '../money.ts'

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
    default:
      return null
  }
}

const METHOD_TEXT: Record<string, string> = {
  equal: 'por igual',
  shares: 'por partes',
  percentages: 'por porcentagem',
  amounts: 'por valores',
  items: 'por itens',
  mixed: 'no misto',
}

// "Ana", "Ana e Bia", "Ana, Bia e Caio"
function joinNames(names: string[]): string {
  return names.length <= 1 ? names.join('') : `${names.slice(0, -1).join(', ')} e ${names[names.length - 1]}`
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

// "hoje", "ontem" ou o dia e o mês (20/11), no fuso do aparelho
export function dayLabel(at: string, now: Date = new Date()): string {
  const day = new Date(at)
  const startOf = (date: Date) => new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime()
  const days = Math.round((startOf(now) - startOf(day)) / 86_400_000)
  if (days === 0) return 'hoje'
  if (days === 1) return 'ontem'
  return day.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })
}
