import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../App.tsx'
import type { Settlement } from '../api/settlement.ts'
import type { Tab, TabOrder } from '../api/tab.ts'
import { localToday } from '../money.ts'
import { BAR, BAR_HISTORY, EMPTY_SETTLEMENT, EMPTY_TAB, LIA, mockApi, SUMMARIES } from '../test/api-mock.ts'
import { axeViolations } from '../test/axe.ts'

// O Bar do Zé: a Lia (você), a Aline e o Diego
const YOU = BAR.you
const ALINE = BAR.members[1].id
const DIEGO = BAR.members[2].id
const GROUP = `/api/groups/${BAR.id}`
const BALDE_ID = '0193f0b2-0000-7000-8000-0000000000f1'
const PORCAO_ID = '0193f0b2-0000-7000-8000-0000000000f2'

function order(overrides: Partial<TabOrder>): TabOrder {
  return {
    id: BALDE_ID,
    description: 'Balde',
    amount: 4500,
    consumers: [YOU, ALINE],
    createdById: YOU,
    createdAt: new Date().toISOString(),
    version: 1,
    undoUntil: null,
    ...overrides,
  }
}

// Um balde de R$ 45,00 (você e a Aline) e um pedido sem nome de R$ 30,00 (o Diego)
const OPEN: Tab = { orders: [order({}), order({ id: PORCAO_ID, description: null, amount: 3000, consumers: [DIEGO] })], total: 7500 }

const PIZZA = {
  id: '0193f0b2-0000-7000-8000-0000000000c1',
  description: 'Pizza',
  date: localToday(),
  total: 9000,
  createdById: YOU,
  paymentMethod: 'single',
  paidBy: [YOU],
  yourTotal: 3000,
  version: 1,
}

const SETTLED = { ...(EMPTY_SETTLEMENT as Settlement), status: 'settled' as const }
const OWING: Settlement = {
  ...(EMPTY_SETTLEMENT as Settlement),
  pending: 3000,
  debts: [{ from: ALINE, to: YOU, amount: 3000, merged: false, canMark: true }],
}

function racha({ tab = OPEN, expenses = [] as unknown[], settlement = EMPTY_SETTLEMENT as Settlement } = {}) {
  return {
    'GET /api/me': { status: 200, body: LIA },
    [`GET ${GROUP}`]: { status: 200, body: BAR },
    [`GET ${GROUP}/history`]: { status: 200, body: BAR_HISTORY },
    [`GET ${GROUP}/expenses`]: { status: 200, body: expenses },
    [`GET ${GROUP}/settlement`]: { status: 200, body: settlement },
    [`GET ${GROUP}/tab`]: { status: 200, body: tab },
  }
}

function start(path: string) {
  window.history.replaceState(null, '', path)
  return render(<App />)
}

beforeEach(() => {
  window.localStorage.clear()
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('a comanda no Resumo', () => {
  it('mostra cada pedido, quem pediu e o total, com anotar e fechar a conta no rodapé', async () => {
    mockApi(racha())
    start(`/rachas/${BAR.id}`)

    const card = (await screen.findByRole('heading', { name: 'Comanda aberta' })).closest('div')!.parentElement!
    expect(card).toHaveTextContent('R$ 75,00')
    expect(screen.getByRole('button', { name: 'Mudar Balde: R$ 45,00, de Você e Aline' })).toBeInTheDocument()
    // Sem nome, o pedido aparece pela posição na comanda
    expect(screen.getByRole('button', { name: 'Mudar Pedido 2: R$ 30,00, de Diego' })).toBeInTheDocument()
    expect(screen.getByText('Anote cada pedido quando chegar. No fim, feche a conta e confira com a do bar.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anotar pedido' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Fechar a conta' })).toBeInTheDocument()
    expect(screen.queryByText('Nenhuma conta ainda.')).not.toBeInTheDocument()
  })

  it('com tudo pago até ali, o destaque diz que a comanda ainda entra na conta', async () => {
    mockApi(racha({ expenses: [PIZZA], settlement: SETTLED }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Tudo pago até agora.')).toBeInTheDocument()
    expect(screen.getByText('A comanda aberta entra na conta quando você fechar.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anotar pedido' })).toBeInTheDocument()
  })

  it('sem nada lançado, o rápido começa pela comanda, e lançar direto fica logo abaixo', async () => {
    mockApi(racha({ tab: EMPTY_TAB }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Ainda no bar? Anote cada pedido quando chegar e feche a conta no fim. Já tem a conta na mão? Lance direto.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anotar o primeiro pedido' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Já tenho a conta: lançar' })).toBeInTheDocument()
  })

  it('com contas e sem comanda, "Anotar pedidos" fica sempre logo abaixo, inclusive com tudo pago', async () => {
    const user = userEvent.setup()
    mockApi({ ...racha({ tab: EMPTY_TAB, expenses: [PIZZA], settlement: OWING }), 'GET /api/groups': { status: 200, body: [] } })
    const { unmount } = start(`/rachas/${BAR.id}`)
    expect(await screen.findByRole('button', { name: 'Lançar outra conta' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anotar pedidos' })).toBeInTheDocument()
    unmount()

    mockApi(racha({ tab: EMPTY_TAB, expenses: [PIZZA], settlement: SETTLED }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByRole('button', { name: 'Voltar ao início' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lançar outra conta' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Anotar pedidos' }))
    expect(await screen.findByLabelText('O que chegou?')).toBeInTheDocument()
  })

  it('na aba Contas, a comanda é um cartão que leva ao Resumo, e o rodapé fecha a conta', async () => {
    const user = userEvent.setup()
    mockApi(racha({ expenses: [PIZZA] }))
    start(`/rachas/${BAR.id}/contas`)
    const card = await screen.findByRole('button', { name: 'Ver a comanda aberta: 2 pedidos anotados até agora, R$ 75,00' })
    expect(screen.getByRole('button', { name: /Pizza/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Fechar a conta' })).toBeInTheDocument()
    await user.click(card)
    expect(await screen.findByRole('tab', { name: 'Resumo' })).toHaveAttribute('aria-selected', 'true')
  })

  it('se atualiza sozinha a cada 15 segundos com a tela aberta', async () => {
    const intervals = vi.spyOn(window, 'setInterval')
    const api = mockApi(racha({ tab: { orders: [order({})], total: 4500 } }))
    start(`/rachas/${BAR.id}`)
    await screen.findByRole('button', { name: /Mudar Balde/ })
    // O relógio é ligado logo depois de a tela aparecer
    await waitFor(() => expect(intervals.mock.calls.some(([, delay]) => delay === 15_000)).toBe(true))
    const refresh = intervals.mock.calls.find(([, delay]) => delay === 15_000)

    // A Bia anotou um pedido no celular dela
    api.set(`GET ${GROUP}/tab`, { status: 200, body: OPEN })
    ;(refresh![0] as () => void)()
    expect(await screen.findByRole('button', { name: /Mudar Pedido 2/ })).toBeInTheDocument()
  })
})

describe('anotar e mudar um pedido', () => {
  it('anota com "Todo mundo", mostra como divide e dá para desfazer', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...racha({ tab: EMPTY_TAB }),
      [`POST ${GROUP}/tab/orders`]: { status: 201, body: order({ amount: 10000, consumers: [YOU, ALINE, DIEGO], undoUntil: new Date().toISOString() }) },
      [`POST ${GROUP}/tab/orders/${BALDE_ID}/undo`]: { status: 204 },
    })
    start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Anotar o primeiro pedido' }))

    await user.type(await screen.findByLabelText('O que chegou?'), 'Balde')
    await user.type(screen.getByLabelText('Quanto custou'), '100')
    const anotar = screen.getByRole('button', { name: 'Anotar' })
    expect(screen.getByText('Toque em quem pediu. Pedido de mais de uma pessoa é dividido entre elas.')).toBeInTheDocument()
    expect(anotar).toBeDisabled()

    const who = screen.getByRole('group', { name: 'Quem pediu?' })
    await user.click(within(who).getByRole('button', { name: 'Todo mundo' }))
    expect(within(who).getByRole('button', { name: 'Diego' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByText('R$ 33,33 pra cada um dos 3; o centavo que sobra entra no total da conta.')).toBeInTheDocument()
    // Tocar de novo desmarca todos
    await user.click(within(who).getByRole('button', { name: 'Todo mundo' }))
    expect(within(who).getByRole('button', { name: 'Aline' })).toHaveAttribute('aria-pressed', 'false')
    await user.click(within(who).getByRole('button', { name: 'Todo mundo' }))
    await user.click(anotar)

    expect(await screen.findByRole('status')).toHaveTextContent('Anotado: Balde.')
    expect(api.calls.find((c) => c.method === 'POST' && c.path === `${GROUP}/tab/orders`)!.body).toEqual({
      description: 'Balde',
      amount: 10000,
      consumers: [YOU, ALINE, DIEGO],
    })
    await user.click(screen.getByRole('button', { name: 'Desfazer' }))
    expect(await screen.findByText('Pronto, desfeito.')).toBeInTheDocument()
    expect(api.calls.find((c) => c.path.endsWith('/undo'))!.body).toEqual({ version: 1 })
  })

  it('o valor precisa ser maior que zero', async () => {
    const user = userEvent.setup()
    mockApi(racha({ tab: EMPTY_TAB }))
    start(`/rachas/${BAR.id}/comanda/novo`)
    await user.type(await screen.findByLabelText('Quanto custou'), '0')
    await user.click(screen.getByRole('button', { name: 'Diego' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Digite um valor maior que zero, como 24,00.')
    expect(screen.getByRole('button', { name: 'Anotar' })).toBeDisabled()
  })

  it('qualquer pessoa muda um pedido; tirar da comanda tem "Desfazer"', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...racha(),
      [`PUT ${GROUP}/tab/orders/${BALDE_ID}`]: { status: 200, body: order({ amount: 5000, version: 2, undoUntil: new Date().toISOString() }) },
      [`DELETE ${GROUP}/tab/orders/${BALDE_ID}?version=1`]: { status: 200, body: { version: 2, undoUntil: new Date().toISOString() } },
    })
    const { unmount } = start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: /Mudar Balde/ }))

    const value = await screen.findByLabelText('Quanto custou')
    expect(screen.getByLabelText('O que chegou?')).toHaveValue('Balde')
    expect(value).toHaveValue('45,00')
    expect(screen.getByText('R$ 22,50 pra cada um dos 2.')).toBeInTheDocument()
    await user.clear(value)
    await user.type(value, '50')
    await user.click(screen.getByRole('button', { name: 'Salvar pedido' }))
    expect(await screen.findByRole('status')).toHaveTextContent('Atualizado: Balde.')
    expect(api.calls.find((c) => c.method === 'PUT')!.body).toEqual({ description: 'Balde', amount: 5000, consumers: [YOU, ALINE], version: 1 })
    unmount()

    start(`/rachas/${BAR.id}/comanda/${BALDE_ID}`)
    await user.click(await screen.findByRole('button', { name: 'Tirar da comanda' }))
    expect(await screen.findByRole('status')).toHaveTextContent('Tirado da comanda: Balde.')
    expect(screen.getByRole('button', { name: 'Desfazer' })).toBeInTheDocument()
  })

  it('um pedido que já saiu da comanda avisa', async () => {
    mockApi(racha({ tab: EMPTY_TAB }))
    start(`/rachas/${BAR.id}/comanda/${BALDE_ID}`)
    expect(await screen.findByRole('heading', { name: 'Esse pedido não está mais na comanda' })).toBeInTheDocument()
  })
})

describe('fechar a conta', () => {
  const PREVIEW = {
    subtotal: 7500,
    fee: 750,
    total: 8250,
    shares: [
      { memberId: YOU, consumption: 2250, fee: 225, total: 2475, paid: 8250, extraCents: 0 },
      { memberId: ALINE, consumption: 2250, fee: 225, total: 2475, paid: 0, extraCents: 0 },
      { memberId: DIEGO, consumption: 3000, fee: 300, total: 3300, paid: 0, extraCents: 0 },
    ],
  }

  async function toSummary(user: ReturnType<typeof userEvent.setup>) {
    await user.click(await screen.findByRole('button', { name: 'Fechar a conta' }))
    const value = await screen.findByLabelText('Quanto deu a conta do bar?')
    expect(value).toHaveValue('75,00')
    expect(value).toHaveAccessibleDescription(
      'A comanda soma R$ 75,00, sem a taxa. Se a conta do bar veio diferente, corrija aqui; o que faltar dá pra anotar nos itens.',
    )
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/comanda/fechar`)
    await user.click(screen.getByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    // A divisão por itens já vem marcada, com os pedidos
    expect(await screen.findByRole('radio', { name: /Por itens/ })).toBeChecked()
    await user.click(screen.getByRole('button', { name: 'Continuar' }))
    expect(await screen.findByLabelText('Nome do item 2')).toHaveValue('Pedido 2')
    expect(screen.getByLabelText('Valor do item 1')).toHaveValue('45,00')
    await user.click(screen.getByRole('button', { name: 'Continuar' }))
    await screen.findByRole('heading', { name: 'Quem paga quanto' })
  }

  it('os pedidos viram a conta, e um pedido anotado no meio fica na comanda, com aviso', async () => {
    const user = userEvent.setup()
    const late = order({ id: '0193f0b2-0000-7000-8000-0000000000f3', description: 'Água', amount: 800, consumers: [ALINE] })
    const api = mockApi({
      ...racha(),
      [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW },
      [`POST ${GROUP}/tab/close`]: {
        status: 201,
        body: { expense: { ...PIZZA, id: '0193f0b2-0000-7000-8000-0000000000c2', description: 'Comanda', version: 1 }, left: [late] },
      },
    })
    start(`/rachas/${BAR.id}`)
    await toSummary(user)
    await user.click(screen.getByRole('button', { name: 'Salvar conta' }))

    expect(await screen.findByRole('status')).toHaveTextContent(
      'Conta salva: Comanda. Chegou um pedido enquanto você fechava: Água (R$ 8,00). Ele ficou na comanda.',
    )
    const body = api.calls.find((c) => c.path === `${GROUP}/tab/close`)!.body as {
      expense: { subtotal: number; split: unknown }
      orders: unknown
    }
    expect(body.orders).toEqual([
      { id: BALDE_ID, version: 1 },
      { id: PORCAO_ID, version: 1 },
    ])
    expect(body.expense.subtotal).toBe(7500)
    expect(body.expense.split).toEqual({
      method: 'items',
      items: [
        { description: 'Balde', cents: 4500, consumers: [YOU, ALINE] },
        { description: 'Pedido 2', cents: 3000, consumers: [DIEGO] },
      ],
    })
  })

  it('se a comanda mudou no meio, pede para conferir e leva à comanda', async () => {
    const user = userEvent.setup()
    mockApi({
      ...racha(),
      [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW },
      [`POST ${GROUP}/tab/close`]: { status: 409, body: { error: 'A comanda mudou enquanto você fechava a conta. Confira os pedidos de novo.' } },
    })
    start(`/rachas/${BAR.id}`)
    await toSummary(user)
    await user.click(screen.getByRole('button', { name: 'Salvar conta' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('A comanda mudou enquanto você fechava a conta. Confira os pedidos de novo.')
    await user.click(screen.getByRole('button', { name: 'Ver a comanda' }))
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}`)
  })
})

describe('a comanda no início', () => {
  it('o selo diz o total da comanda quando ninguém deve nada', async () => {
    mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/groups': { status: 200, body: [{ ...SUMMARIES[0], openTab: 11200 }] },
    })
    start('/')
    expect(await screen.findByText('Comanda aberta: R$ 112,00')).toBeInTheDocument()
  })
})

describe('acessibilidade das telas da comanda', () => {
  it.each([
    ['o resumo com a comanda', `/rachas/${BAR.id}`],
    ['a aba Contas com a comanda', `/rachas/${BAR.id}/contas`],
    ['anotar um pedido', `/rachas/${BAR.id}/comanda/novo`],
    ['mudar um pedido', `/rachas/${BAR.id}/comanda/${BALDE_ID}`],
  ])('%s não tem violações da WCAG 2.2 AA', async (_, path) => {
    mockApi(racha({ expenses: [PIZZA] }))
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    await screen.findAllByText(/Comanda aberta|O que chegou\?/)
    expect(await axeViolations(container)).toEqual([])
  })
})
