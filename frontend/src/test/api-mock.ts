import { vi } from 'vitest'

// API simulada para os testes de tela: cada rota ("MÉTODO /caminho") responde o que o teste
// mandar, e todas as chamadas ficam guardadas para conferir corpo e cabeçalhos.
type Reply = { status: number; body?: unknown }
// 'offline': o pedido nem sai do aparelho, como o fetch sem internet
type Route = Reply | 'offline' | ((body: unknown) => Reply)
export type ApiCall = { method: string; path: string; body: unknown; headers: Headers }

export function mockApi(routes: Record<string, Route>) {
  const calls: ApiCall[] = []
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const path = typeof input === 'string' ? input : input.toString()
    const method = init?.method ?? 'GET'
    const body: unknown = init?.body ? JSON.parse(String(init.body)) : undefined
    calls.push({ method, path, body, headers: new Headers(init?.headers) })
    const route = routes[`${method} ${path}`]
    if (!route) return new Response(null, { status: 404 })
    if (route === 'offline') throw new TypeError('Failed to fetch')
    const reply = typeof route === 'function' ? route(body) : route
    return new Response(reply.body === undefined ? null : JSON.stringify(reply.body), {
      status: reply.status,
      headers: { 'Content-Type': 'application/json' },
    })
  })
  vi.stubGlobal('fetch', fetchMock)
  return {
    calls,
    // Troca a resposta de uma rota no meio do teste
    set(key: string, route: Route) {
      routes[key] = route
    },
  }
}

export const LIA = { id: '0193f0b2-0000-7000-8000-000000000001', email: 'lia@exemplo.com', name: 'Lia' }

// O racha Bar do Zé, da Lia, com a Aline e o Diego (que já teve o nome corrigido)
export const BAR = {
  id: '0193f0b2-0000-7000-8000-0000000000b1',
  name: 'Bar do Zé',
  kind: 'quick' as const,
  createdAt: new Date().toISOString(),
  you: '0193f0b2-0000-7000-8000-00000000a001',
  members: [
    { id: '0193f0b2-0000-7000-8000-00000000a001', name: 'Lia', hasAccount: true, isAdmin: true },
    { id: '0193f0b2-0000-7000-8000-00000000a002', name: 'Aline', hasAccount: false, isAdmin: false },
    { id: '0193f0b2-0000-7000-8000-00000000a003', name: 'Diego', hasAccount: false, isAdmin: false },
  ],
}

export const BAR_HISTORY = [
  {
    id: 'e2',
    at: new Date().toISOString(),
    actorId: '0193f0b2-0000-7000-8000-00000000a001',
    type: 'member_renamed',
    data: { memberId: '0193f0b2-0000-7000-8000-00000000a003', from: 'Dieog', to: 'Diego' },
  },
  { id: 'e1', at: new Date().toISOString(), actorId: '0193f0b2-0000-7000-8000-00000000a001', type: 'created', data: { people: ['Aline', 'Dieog'] } },
]

export const SUMMARIES = [
  { id: BAR.id, name: 'Bar do Zé', kind: 'quick', people: 3, expenses: 0, yourBalance: 0, status: 'open' },
  { id: '0193f0b2-0000-7000-8000-0000000000f1', name: 'Viagem de fim de ano', kind: 'ongoing', people: 3, expenses: 0, yourBalance: 0, status: 'open' },
]

// A comanda de um racha sem pedidos anotados
export const EMPTY_TAB = { orders: [], total: 0 }

// O acerto de um racha sem contas (ninguém deve nada), visto por quem administra
export const EMPTY_SETTLEMENT = {
  status: 'open',
  simplifyDebts: true,
  closedAt: null,
  pending: 0,
  balances: [],
  debts: [],
  payments: [],
  canChangeSimplify: true,
  canClose: false,
}

// Um código de link de convite (22 caracteres, como os da API)
export const INVITE_TOKEN = 'convite-do-bar-do-ze-1'
export const INVITE_PREVIEW = {
  name: 'Bar do Zé',
  kind: 'quick',
  people: [
    { id: '0193f0b2-0000-7000-8000-00000000a002', name: 'Aline' },
    { id: '0193f0b2-0000-7000-8000-00000000a003', name: 'Diego' },
  ],
  groupId: null,
}
