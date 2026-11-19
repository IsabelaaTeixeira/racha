// Junta classes do Tailwind ignorando as vazias. Pequeno de propósito: as variantes
// dos componentes nunca repetem a mesma propriedade, então não há conflito a resolver.
export function cx(...classes: Array<string | false | null | undefined>): string {
  return classes.filter(Boolean).join(' ')
}
