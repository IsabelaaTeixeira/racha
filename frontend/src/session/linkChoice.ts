// O "Quem é você?" do link de consulta, lembrado só neste aparelho, para cada link (escolha de
// 03/12/2026). Nada vai para o servidor; guarda no máximo os 20 links mais recentes.
const STORAGE_KEY = 'racha.link-me'
const MAX_LINKS = 20

type Choices = Record<string, { memberId: string; at: number }>

function read(): Choices {
  try {
    const value: unknown = JSON.parse(window.localStorage.getItem(STORAGE_KEY) ?? '{}')
    return value && typeof value === 'object' ? (value as Choices) : {}
  } catch {
    return {}
  }
}

export function linkChoice(token: string): string | null {
  const choice = read()[token]
  return choice && typeof choice.memberId === 'string' ? choice.memberId : null
}

export function rememberLinkChoice(token: string, memberId: string | null, now: number = Date.now()): void {
  try {
    const choices = read()
    if (memberId) choices[token] = { memberId, at: now }
    else delete choices[token]
    const recent = Object.entries(choices).sort(([, a], [, b]) => b.at - a.at).slice(0, MAX_LINKS)
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(Object.fromEntries(recent)))
  } catch {
    // Sem armazenamento: a pessoa escolhe de novo na próxima vez
  }
}
