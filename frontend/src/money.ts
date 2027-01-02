// Dinheiro no site: sempre centavos inteiros, como na API. O texto segue o jeito brasileiro
// ("R$ 1.234,56") com espaço comum depois do R$, igual às mensagens que a API manda.

export const MAX_SUBTOTAL = 100_000_000
export const MAX_SERVICE_FEE = 3000
export const DEFAULT_SERVICE_FEE = 1000

function groupThousands(value: number): string {
  return String(value).replace(/\B(?=(\d{3})+(?!\d))/g, '.')
}

// 123456 → "R$ 1.234,56"
export function formatMoney(cents: number): string {
  const sign = cents < 0 ? '-' : ''
  const abs = Math.abs(cents)
  return `${sign}R$ ${groupThousands(Math.floor(abs / 100))},${String(abs % 100).padStart(2, '0')}`
}

// O valor para um campo, sem o "R$" (que fica fora do campo): 123456 → "1.234,56"
export function moneyInput(cents: number): string {
  return formatMoney(cents).slice(3)
}

// O valor digitado, em centavos: aceita "196", "196,5", "1.234,56" e também o ponto como
// vírgula ("196.50"), que alguns teclados mostram. null se não for um valor.
export function parseMoney(text: string): number | null {
  let clean = text.replace(/R\$/gi, '').replace(/\s/g, '')
  if (!clean) return null
  // Sem vírgula e com 1 ou 2 dígitos depois do último ponto: o ponto é a vírgula
  if (!clean.includes(',') && /\.\d{1,2}$/.test(clean)) {
    const last = clean.lastIndexOf('.')
    clean = `${clean.slice(0, last)},${clean.slice(last + 1)}`
  }
  if (!/^(\d{1,3}(\.\d{3})+|\d+)(,\d{1,2})?$/.test(clean)) return null
  const [whole, fraction = ''] = clean.replace(/\./g, '').split(',')
  const cents = Number(whole) * 100 + Number(fraction.padEnd(2, '0'))
  return Number.isSafeInteger(cents) ? cents : null
}

// Porcentagem em centésimos de ponto, como na API (1050 = 10,5%): "10,5"
export function percentInput(basisPoints: number): string {
  const whole = Math.floor(basisPoints / 100)
  const fraction = basisPoints % 100
  if (fraction === 0) return String(whole)
  return fraction % 10 === 0 ? `${whole},${fraction / 10}` : `${whole},${String(fraction).padStart(2, '0')}`
}

// 1050 → "10,5%"
export function formatPercent(basisPoints: number): string {
  return `${percentInput(basisPoints)}%`
}

// "12,5" → 1250; aceita até duas casas, com vírgula ou ponto. null se não for um número.
export function parsePercent(text: string): number | null {
  const clean = text.replace('%', '').trim().replace('.', ',')
  if (!/^\d{1,3}(,\d{1,2})?$/.test(clean)) return null
  const [whole, fraction = ''] = clean.split(',')
  return Number(whole) * 100 + Number(fraction.padEnd(2, '0'))
}

// A taxa de serviço em centavos: arredondada ao centavo mais próximo, como na API
export function serviceFee(subtotal: number, basisPoints: number): number {
  return Math.floor((subtotal * basisPoints + 5000) / 10_000)
}

// Divide um valor conforme os pesos, do mesmo jeito que o motor da API: cada pessoa fica com
// a parte inteira, e os centavos que sobram vão um a um, na ordem, para quem tinha fração.
// Serve para mostrar os valores enquanto a pessoa digita; o resumo usa o cálculo da API.
export function distribute(amount: number, weights: number[]): number[] {
  const sum = weights.reduce((a, b) => a + b, 0)
  if (sum <= 0 || amount <= 0) return weights.map(() => 0)
  const parts = weights.map((w) => Math.floor((amount * w) / sum))
  const fraction = weights.map((w) => (amount * w) % sum !== 0)
  let left = amount - parts.reduce((a, b) => a + b, 0)
  for (let i = 0; i < parts.length && left > 0; i++) {
    if (fraction[i]) {
      parts[i] += 1
      left -= 1
    }
  }
  return parts
}

// Como um pedido se divide por igual entre quem consumiu: "R$ 15,00 pra cada um dos 3." O
// centavo que sobra não tem dono aqui: a API decide no total da conta, já com a taxa
export function sharedItemText(amount: number, people: number): string {
  const left = amount % people
  const each = `${formatMoney(Math.floor(amount / people))} pra cada um dos ${people}`
  if (left === 0) return `${each}.`
  return `${each}; ${left === 1 ? 'o centavo que sobra entra' : `os ${left} centavos que sobram entram`} no total da conta.`
}

// O dia de hoje no aparelho, como a API recebe ("2026-11-20")
export function localToday(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}

// "hoje", "ontem" ou o dia e o mês (18/11) de uma data da API ("2026-11-18")
export function dateLabel(date: string, now: Date = new Date()): string {
  const [year, month, day] = date.split('-').map(Number)
  const then = new Date(year, month - 1, day).getTime()
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime()
  const days = Math.round((today - then) / 86_400_000)
  if (days === 0) return 'hoje'
  if (days === 1) return 'ontem'
  return `${String(day).padStart(2, '0')}/${String(month).padStart(2, '0')}`
}
