import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../App.tsx'
import type { Group } from '../api/groups.ts'
import type { Payment, Settlement } from '../api/settlement.ts'
import { localToday } from '../money.ts'
import { BAR, BAR_HISTORY, EMPTY_SETTLEMENT, EMPTY_TAB, LIA, mockApi, SUMMARIES } from '../test/api-mock.ts'
import { axeViolations } from '../test/axe.ts'

// O Bar do Zé: a Lia (você, admin), a Aline e o Diego (sem conta) e, em alguns testes, a Bia (com
// conta, sem ser admin)
const YOU = BAR.you
const ALINE = BAR.members[1].id
const DIEGO = BAR.members[2].id
const BIA = '0193f0b2-0000-7000-8000-00000000a005'
const GROUP = `/api/groups/${BAR.id}`
const PAYMENT_ID = '0193f0b2-0000-7000-8000-0000000000d1'
const WITH_BIA: Group = { ...BAR, members: [...BAR.members, { id: BIA, name: 'Bia', hasAccount: true, isAdmin: false }] }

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

// A Pizza de R$ 90,00 paga pela Lia: a Aline e o Diego devem R$ 30,00 cada
const OWING: Settlement = {
  ...(EMPTY_SETTLEMENT as Settlement),
  pending: 6000,
  balances: [
    { memberId: YOU, paid: 9000, consumed: 3000, sent: 0, received: 0, balance: 6000 },
    { memberId: ALINE, paid: 0, consumed: 3000, sent: 0, received: 0, balance: -3000 },
    { memberId: DIEGO, paid: 0, consumed: 3000, sent: 0, received: 0, balance: -3000 },
  ],
  debts: [
    { from: ALINE, to: YOU, amount: 3000, merged: false, canMark: true },
    { from: DIEGO, to: YOU, amount: 3000, merged: false, canMark: true },
  ],
  canClose: true,
}

function payment(overrides: Partial<Payment> = {}): Payment {
  return {
    id: PAYMENT_ID,
    from: ALINE,
    to: YOU,
    amount: 2000,
    recordedById: YOU,
    recordedAt: new Date().toISOString(),
    canDelete: true,
    undoUntil: null,
    ...overrides,
  }
}

function racha(settlement: Settlement, group: Group = BAR) {
  return {
    'GET /api/me': { status: 200, body: LIA },
    [`GET ${GROUP}`]: { status: 200, body: group },
    [`GET ${GROUP}/history`]: { status: 200, body: BAR_HISTORY },
    [`GET ${GROUP}/expenses`]: { status: 200, body: [PIZZA] },
    [`GET ${GROUP}/settlement`]: { status: 200, body: settlement },
    [`GET ${GROUP}/tab`]: { status: 200, body: EMPTY_TAB },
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

describe('o Resumo do acerto', () => {
  it('quem recebe vê o "Recebi"; quem deve e os outros veem quem marca, se quem recebe tem conta', async () => {
    // Vendo como a Bia, que não administra: ela deve à Lia; o Diego deve à Lia e à Aline
    const asBia = { ...WITH_BIA, you: BIA }
    const settlement: Settlement = {
      ...OWING,
      balances: [{ memberId: BIA, paid: 0, consumed: 3000, sent: 0, received: 0, balance: -3000 }],
      debts: [
        { from: BIA, to: YOU, amount: 3000, merged: false, canMark: false },
        { from: DIEGO, to: YOU, amount: 3000, merged: false, canMark: false },
        { from: DIEGO, to: ALINE, amount: 1500, merged: false, canMark: false },
      ],
      canChangeSimplify: false,
      canClose: false,
    }
    mockApi(racha(settlement, asBia))
    start(`/rachas/${BAR.id}`)

    expect(await screen.findByText('A sua parte')).toBeInTheDocument()
    expect(screen.getByText('Você deve pra Lia:')).toBeInTheDocument()
    const rows = within(screen.getByRole('heading', { name: 'Quem tá devendo' }).parentElement!).getAllByRole('listitem')
    expect(rows).toHaveLength(3)
    expect(rows[0]).toHaveTextContent('Você R$ 30,00devendopra Lia')
    // Na própria dívida, sem chave de quem recebe, a linha diz isso (M5)
    expect(rows[0]).toHaveTextContent('Lia ainda não cadastrou a chave Pix.')
    expect(rows[1]).toHaveTextContent('Lia marca como pago quando receber.')
    // A Aline não tem conta: quem administra marca, e a regra fica nas perguntas da engrenagem
    expect(rows[2]).toHaveTextContent('Diego R$ 15,00devendopra Aline')
    expect(rows[2]).not.toHaveTextContent('marca como pago')
    expect(screen.queryByRole('button', { name: /^Marcar que/ })).not.toBeInTheDocument()
  })

  it('quem administra marca no lugar de quem não tem conta', async () => {
    mockApi(racha({ ...OWING, debts: [{ from: DIEGO, to: ALINE, amount: 1500, merged: false, canMark: true }] }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByRole('button', { name: 'Marcar que Diego pagou R$ 15,00 pra Aline' })).toHaveTextContent(
      'Marcar como pago',
    )
  })

  it('"Por que esse valor?" explica a dívida juntada, e diz quem pode desligar', async () => {
    const user = userEvent.setup()
    const merged = { ...OWING, debts: [{ from: DIEGO, to: YOU, amount: 6000, merged: true, canMark: true }] }
    mockApi(racha(merged))
    const { unmount } = start(`/rachas/${BAR.id}`)
    const why = await screen.findByRole('button', { name: 'Por que esse valor?' })
    expect(why).toHaveAttribute('aria-expanded', 'false')
    await user.click(why)
    expect(why).toHaveAttribute('aria-expanded', 'true')
    expect(
      screen.getByText(
        'Pra ter menos Pix, o Racha juntou as dívidas do grupo. Em vez de pagar uma parte pra cada pessoa, Diego faz uma transferência só, de R$ 60,00, pra você. No fim, todo mundo fica com o mesmo saldo. Dá pra desligar isso na engrenagem.',
      ),
    ).toBeInTheDocument()
    unmount()

    mockApi(racha({ ...merged, canChangeSimplify: false }))
    start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Por que esse valor?' }))
    expect(screen.getByText(/Quem administra o racha pode desligar isso na engrenagem\.$/)).toBeInTheDocument()
  })

  it('o que já voltou aparece no destaque, e "Já pagaram" mostra os 5 mais recentes', async () => {
    const user = userEvent.setup()
    const payments = Array.from({ length: 6 }, (_, i) =>
      payment({ id: `0193f0b2-0000-7000-8000-0000000000e${i}`, from: i % 2 ? DIEGO : ALINE, amount: 100 * (i + 1) }),
    )
    const settlement = {
      ...OWING,
      balances: [{ memberId: YOU, paid: 9000, consumed: 3000, sent: 0, received: 2100, balance: 3900 }],
      debts: [{ from: ALINE, to: YOU, amount: 3900, merged: false, canMark: true }],
      payments,
    }
    mockApi(racha(settlement))
    start(`/rachas/${BAR.id}`)

    expect(await screen.findByText('Você pagou R$ 90,00. Já voltou R$ 21,00. Falta voltar:')).toBeInTheDocument()
    const paid = screen.getByRole('heading', { name: 'Já pagaram' }).parentElement!
    expect(within(paid).getAllByRole('listitem')).toHaveLength(5)
    expect(within(paid).getAllByRole('listitem')[0]).toHaveTextContent('Aline R$ 1,00pago')

    await user.click(screen.getByRole('button', { name: 'Ver todos os pagamentos (6)' }))
    expect(await screen.findByRole('heading', { name: 'Já pagaram', level: 1 })).toBeInTheDocument()
    expect(screen.getAllByRole('listitem')).toHaveLength(6)
    // O pagamento aberto da lista volta para a lista
    await user.click(screen.getByRole('button', { name: /R\$ 6,00/ }))
    expect(await screen.findByRole('heading', { name: 'Diego te pagou R$ 6,00.' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Voltar' }))
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pagamentos`)
  })

  it('com tudo pago, o Racha rápido está fechado e o Resumo leva de volta ao início', async () => {
    const user = userEvent.setup()
    mockApi({
      ...racha({ ...OWING, status: 'settled', pending: 0, debts: [], payments: [payment({ amount: 3000 })] }),
      'GET /api/groups': { status: 200, body: [] },
    })
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Racha fechado.')).toBeInTheDocument()
    expect(screen.getByText('Tudo pago, sem treta.')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Quem tá devendo' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Lançar outra conta' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Voltar ao início' }))
    expect(window.location.pathname).toBe('/')
  })

  it('o Racha fixo sem dívidas está "Tudo certo", e o encerrado com pendência diz quanto faltou', async () => {
    mockApi(racha({ ...OWING, debts: [] }, { ...BAR, kind: 'ongoing' }))
    const { unmount } = start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Tudo certo.')).toBeInTheDocument()
    expect(screen.getByText('Ninguém deve nada agora.')).toBeInTheDocument()
    unmount()

    mockApi(racha({ ...OWING, status: 'closedWithPending', closedAt: new Date().toISOString(), canClose: false }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Encerrado com pendência.')).toBeInTheDocument()
    expect(screen.getByText('Ficou faltando acertar:')).toBeInTheDocument()
    expect(screen.getByText('R$ 60,00')).toBeInTheDocument()
  })
})

describe('marcar um pagamento', () => {
  it('"Recebi" abre com o valor todo; um pagamento parcial é só mudar o número, e dá para desfazer', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...racha(OWING),
      [`POST ${GROUP}/payments`]: { status: 201, body: payment() },
      [`POST ${GROUP}/payments/${PAYMENT_ID}/undo`]: { status: 204 },
    })
    start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Marcar que Aline pagou R$ 30,00' }))

    const field = await screen.findByLabelText('Quanto Aline te pagou?')
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pagamentos/novo/${ALINE}/${YOU}`)
    expect(field).toHaveValue('30,00')
    expect(field).toHaveAccessibleDescription('Aline deve R$ 30,00 pra você. Se pagou só uma parte, mude o valor.')
    const mark = screen.getByRole('button', { name: 'Marcar como pago' })

    await user.clear(field)
    await user.type(field, '40')
    expect(screen.getByRole('alert')).toHaveTextContent('O pagamento não pode passar do que falta: R$ 30,00.')
    expect(mark).toBeDisabled()
    await user.clear(field)
    await user.type(field, '0')
    expect(screen.getByRole('alert')).toHaveTextContent('O valor precisa ser maior que zero.')
    await user.clear(field)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(mark).toBeDisabled()

    await user.type(field, '20')
    await user.click(mark)
    expect(await screen.findByRole('status')).toHaveTextContent('Marcado: Aline pagou R$ 20,00.')
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}`)
    expect(api.calls.find((c) => c.method === 'POST' && c.path === `${GROUP}/payments`)!.body).toEqual({ from: ALINE, to: YOU, amount: 2000 })

    await user.click(screen.getByRole('button', { name: 'Desfazer' }))
    expect(await screen.findByText('Pronto, desfeito.')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path === `${GROUP}/payments/${PAYMENT_ID}/undo`)).toBe(true)
  })

  it('quem administra marca no lugar de quem não tem conta, e a API avisa se a dívida mudou', async () => {
    const user = userEvent.setup()
    mockApi({
      ...racha({ ...OWING, debts: [{ from: DIEGO, to: ALINE, amount: 1500, merged: false, canMark: true }] }),
      [`POST ${GROUP}/payments`]: { status: 409, body: { error: 'Essa dívida não existe mais. Veja como ficou o acerto.' } },
    })
    start(`/rachas/${BAR.id}/pagamentos/novo/${DIEGO}/${ALINE}`)
    const field = await screen.findByLabelText('Quanto Diego pagou pra Aline?')
    expect(field).toHaveAccessibleDescription('Diego deve R$ 15,00 pra Aline. Se pagou só uma parte, mude o valor.')
    await user.click(screen.getByRole('button', { name: 'Marcar como pago' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Essa dívida não existe mais. Veja como ficou o acerto.')
  })

  it('uma dívida que já não existe não abre o "Recebi"', async () => {
    mockApi(racha({ ...OWING, debts: [] }))
    start(`/rachas/${BAR.id}/pagamentos/novo/${ALINE}/${YOU}`)
    expect(await screen.findByRole('heading', { name: 'Essa dívida não existe mais' })).toBeInTheDocument()
  })
})

describe('um pagamento', () => {
  it('mostra quem marcou e quando; quem recebeu apaga, com confirmação, e dá para desfazer', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...racha({ ...OWING, payments: [payment()] }),
      [`DELETE ${GROUP}/payments/${PAYMENT_ID}`]: { status: 200, body: { undoUntil: new Date().toISOString() } },
      [`POST ${GROUP}/payments/${PAYMENT_ID}/undo`]: { status: 200, body: payment() },
    })
    start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: /^Aline R\$ 20,00/ }))

    expect(await screen.findByRole('heading', { name: 'Aline te pagou R$ 20,00.' })).toBeInTheDocument()
    expect(screen.getByText(/^Marcado por você hoje, às \d{2}:\d{2}\.$/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Apagar este pagamento' }))
    expect(screen.getByText('Apagar o pagamento de Aline (R$ 20,00)?')).toBeInTheDocument()
    expect(screen.getByText('A dívida volta para a lista, e a mudança fica no histórico.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sim, apagar' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Apagado: o pagamento de Aline (R$ 20,00).')
    expect(api.calls.some((c) => c.method === 'DELETE' && c.path === `${GROUP}/payments/${PAYMENT_ID}`)).toBe(true)
    await user.click(screen.getByRole('button', { name: 'Desfazer' }))
    expect(await screen.findByText('Pronto, desfeito.')).toBeInTheDocument()
  })

  it('todo mundo abre o pagamento; só quem pode apagar vê o botão', async () => {
    const asBia = { ...WITH_BIA, you: BIA }
    mockApi(racha({ ...OWING, payments: [payment({ canDelete: false, recordedById: YOU })] }, asBia))
    const { unmount } = start(`/rachas/${BAR.id}/pagamentos/${PAYMENT_ID}`)
    expect(await screen.findByRole('heading', { name: 'Aline pagou R$ 20,00 pra Lia.' })).toBeInTheDocument()
    expect(screen.getByText(/^Marcado por Lia hoje/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Apagar este pagamento' })).not.toBeInTheDocument()
    expect(screen.getByText('Só quem recebeu apaga este pagamento.')).toBeInTheDocument()
    unmount()

    mockApi(racha({ ...OWING, payments: [payment({ to: ALINE, from: DIEGO, canDelete: false })] }, asBia))
    start(`/rachas/${BAR.id}/pagamentos/${PAYMENT_ID}`)
    expect(await screen.findByText('Só quem administra o racha apaga este pagamento.')).toBeInTheDocument()
  })

  it('um pagamento que já foi apagado avisa', async () => {
    mockApi(racha(OWING))
    start(`/rachas/${BAR.id}/pagamentos/${PAYMENT_ID}`)
    expect(await screen.findByRole('heading', { name: 'Esse pagamento não existe mais' })).toBeInTheDocument()
  })
})

describe('a engrenagem do acerto', () => {
  it('quem administra liga e desliga a simplificação; para os outros, a chave fica travada', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...racha(OWING), [`PATCH ${GROUP}/settings`]: { status: 204 } })
    const { unmount } = start(`/rachas/${BAR.id}/configuracoes`)
    const toggle = await screen.findByRole('switch', { name: 'Simplificar dívidas' })
    expect(toggle).toHaveAttribute('aria-checked', 'true')
    await user.click(toggle)
    expect(toggle).toHaveAttribute('aria-checked', 'false')
    await waitFor(() => expect(api.calls.some((c) => c.method === 'PATCH')).toBe(true))
    expect(api.calls.find((c) => c.method === 'PATCH')!.body).toEqual({ simplifyDebts: false })
    unmount()

    mockApi(racha({ ...OWING, canChangeSimplify: false, canClose: false }, { ...WITH_BIA, you: BIA }))
    start(`/rachas/${BAR.id}/configuracoes`)
    expect(await screen.findByRole('switch', { name: 'Simplificar dívidas' })).toBeDisabled()
    expect(screen.getByText('Só quem administra o racha muda isso.')).toBeInTheDocument()
  })

  it('"Como funciona o acerto?" abre as perguntas, e cada resposta abre ao tocar', async () => {
    const user = userEvent.setup()
    mockApi(racha(OWING))
    start(`/rachas/${BAR.id}/configuracoes`)
    await user.click(await screen.findByRole('button', { name: 'Como funciona o acerto?' }))
    expect(await screen.findByRole('heading', { name: 'Como funciona o acerto?' })).toBeInTheDocument()
    const question = screen.getByRole('button', { name: 'Quem marca um pagamento como pago?' })
    expect(question).toHaveAttribute('aria-expanded', 'false')
    await user.click(question)
    expect(screen.getByText(/quem administra o racha marca no lugar\.$/)).toBeInTheDocument()
  })

  it('quem administra encerra o Racha rápido com pendência, depois de confirmar', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...racha(OWING), [`POST ${GROUP}/close`]: { status: 204 } })
    start(`/rachas/${BAR.id}/configuracoes`)
    // Com dívidas, o racha não pode ser apagado
    expect(await screen.findByText('Ainda tem gente devendo. Dá pra apagar o racha quando tudo estiver pago.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Apagar o racha' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Encerrar o racha' }))
    expect(screen.getByText('Encerrar o racha com R$ 60,00 pendente?')).toBeInTheDocument()
    api.set(`GET ${GROUP}/settlement`, { status: 200, body: { ...OWING, status: 'closedWithPending', canClose: false } })
    await user.click(screen.getByRole('button', { name: 'Encerrar mesmo assim' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Racha encerrado com pendência.')
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Encerrado com pendência.')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path === `${GROUP}/close`)).toBe(true)
  })

  it('sem dívida em aberto, não aparece o encerrar', async () => {
    mockApi(racha({ ...OWING, canClose: false }))
    start(`/rachas/${BAR.id}/configuracoes`)
    expect(await screen.findByRole('button', { name: 'Sair do racha' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Encerrar o racha' })).not.toBeInTheDocument()
  })
})

describe('os rachas encerrados', () => {
  it('saem da lista do início e ficam em "Ver rachas encerrados"', async () => {
    const user = userEvent.setup()
    mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/groups': {
        status: 200,
        body: [
          { ...SUMMARIES[0], expenses: 2, status: 'settled' },
          { ...SUMMARIES[1], expenses: 3, yourBalance: -1500 },
          { ...SUMMARIES[0], id: '0193f0b2-0000-7000-8000-0000000000b2', name: 'Churrasco', expenses: 1, yourBalance: 3000, status: 'closedWithPending' },
        ],
      },
    })
    start('/')
    expect(await screen.findByRole('button', { name: /Viagem de fim de ano/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Bar do Zé/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Ver rachas encerrados (2)' }))
    expect(await screen.findByRole('heading', { name: 'Encerrados' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Bar do Zé/ })).toHaveTextContent('tudo pago')
    expect(screen.getByRole('button', { name: /Churrasco/ })).toHaveTextContent('encerrado com pendência')
    expect(screen.queryByRole('button', { name: /Viagem/ })).not.toBeInTheDocument()
  })
})

describe('acessibilidade das telas do acerto', () => {
  const full = { ...OWING, debts: [{ from: DIEGO, to: YOU, amount: 6000, merged: true, canMark: true }], payments: [payment()] }
  it.each([
    ['o resumo com dívidas e pagamentos', `/rachas/${BAR.id}`],
    ['o "Recebi"', `/rachas/${BAR.id}/pagamentos/novo/${DIEGO}/${YOU}`],
    ['um pagamento', `/rachas/${BAR.id}/pagamentos/${PAYMENT_ID}`],
    ['todos os pagamentos', `/rachas/${BAR.id}/pagamentos`],
    ['a engrenagem', `/rachas/${BAR.id}/configuracoes`],
    ['as perguntas do acerto', `/rachas/${BAR.id}/configuracoes/acerto`],
  ])('%s não tem violações da WCAG 2.2 AA', async (_, path) => {
    mockApi(racha(full))
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    await screen.findAllByText(/R\$|Como funciona|Simplificar/)
    // O "Por que esse valor?" aberto também é conferido
    const why = screen.queryByRole('button', { name: 'Por que esse valor?' })
    if (why) await userEvent.setup().click(why)
    expect(await axeViolations(container)).toEqual([])
  })

  it('a lista de encerrados não tem violações da WCAG 2.2 AA', async () => {
    mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/groups': { status: 200, body: [{ ...SUMMARIES[0], expenses: 2, status: 'settled' }] },
    })
    const { container } = start('/encerrados')
    await screen.findByText('tudo pago')
    expect(await axeViolations(container)).toEqual([])
  })
})
