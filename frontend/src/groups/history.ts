import type { Group, HistoryEntry } from '../api/groups.ts'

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
    default:
      return null
  }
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
