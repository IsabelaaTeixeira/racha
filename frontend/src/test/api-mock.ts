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
