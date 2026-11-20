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
