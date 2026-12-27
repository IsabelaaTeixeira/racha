import type { Group, Member } from '../api/groups.ts'

// Você primeiro; depois, em ordem alfabética (a ordem das listas nas telas)
export function sortedMembers(group: Group): Member[] {
  return [...group.members].sort((a, b) =>
    a.id === group.you ? -1 : b.id === group.you ? 1 : a.name.localeCompare(b.name, 'pt-BR'),
  )
}

// Como a pessoa aparece nas telas: "Você" ou o nome
export function displayName(group: Group, memberId: string | null): string {
  if (memberId === group.you) return 'Você'
  return group.members.find((m) => m.id === memberId)?.name ?? 'Alguém'
}

// O mesmo, no meio de uma frase ("pago por você")
export function inlineName(group: Group, memberId: string | null): string {
  return memberId === group.you ? 'você' : displayName(group, memberId)
}

// A ordem fixa dos centavos que sobram, igual à da API: quem lançou primeiro, depois os nomes
// em minúsculas comparados letra a letra
export function centsOrder(group: Group, launcherId: string | null): string[] {
  const key = (m: Member) => m.name.toLowerCase()
  return [...group.members]
    .sort((a, b) => {
      if (a.id === launcherId) return -1
      if (b.id === launcherId) return 1
      return key(a) < key(b) ? -1 : key(a) > key(b) ? 1 : 0
    })
    .map((m) => m.id)
}

// "Aline", "Aline e Bia", "Aline, Bia e Caio"
export function joinNames(names: string[]): string {
  return names.length <= 1 ? names.join('') : `${names.slice(0, -1).join(', ')} e ${names[names.length - 1]}`
}
