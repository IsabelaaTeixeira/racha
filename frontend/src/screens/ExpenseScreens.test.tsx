import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../App.tsx'
import type { Expense } from '../api/expenses.ts'
import { localToday } from '../money.ts'
import { BAR, BAR_HISTORY, LIA, mockApi, SUMMARIES } from '../test/api-mock.ts'
import { axeViolations } from '../test/axe.ts'

// A conta nova, a tela da conta, a edição, e o que elas mudam na tela do racha

const YOU = BAR.you
const ANA = BAR.members[1].id
const DIEGO = BAR.members[2].id
const GROUP = `/api/groups/${BAR.id}`
const PIZZA_ID = '0193f0b2-0000-7000-8000-0000000000c1'

function start(path: string) {
  window.history.replaceState(null, '', path)
  return render(<App />)
}

// A Pizza: R$ 90,00 por igual entre a Lia (você), a Ana e o Diego, paga pela Lia
const PIZZA: Expense = {
  id: PIZZA_ID,
  description: 'Pizza',
  date: localToday(),
  subtotal: 9000,
  serviceFeeBasisPoints: 0,
  fee: 0,
  total: 9000,
  split: { method: 'equal', participants: [YOU, ANA, DIEGO] },
  payment: { method: 'single', payer: YOU },
  shares: [
    { memberId: YOU, consumption: 3000, fee: 0, total: 3000, paid: 9000, extraCents: 0 },
    { memberId: ANA, consumption: 3000, fee: 0, total: 3000, paid: 0, extraCents: 0 },
    { memberId: DIEGO, consumption: 3000, fee: 0, total: 3000, paid: 0, extraCents: 0 },
  ],
  createdById: YOU,
  createdAt: new Date().toISOString(),
  updatedAt: new Date().toISOString(),
  version: 1,
  canEdit: true,
  undoUntil: null,
}

const PIZZA_SUMMARY = {
  id: PIZZA_ID,
  description: 'Pizza',
  date: localToday(),
  total: 9000,
  createdById: YOU,
  paymentMethod: 'single',
  paidBy: [YOU],
  yourTotal: 3000,
  version: 1,
}

const PIZZA_BALANCES = [
  { memberId: YOU, paid: 9000, consumed: 3000, balance: 6000 },
  { memberId: ANA, paid: 0, consumed: 3000, balance: -3000 },
  { memberId: DIEGO, paid: 0, consumed: 3000, balance: -3000 },
]

const SIGNED_IN = {
  'GET /api/me': { status: 200, body: LIA },
  [`GET ${GROUP}`]: { status: 200, body: BAR },
  [`GET ${GROUP}/history`]: { status: 200, body: BAR_HISTORY },
}

const EMPTY_RACHA = {
  ...SIGNED_IN,
  [`GET ${GROUP}/expenses`]: { status: 200, body: [] },
  [`GET ${GROUP}/balances`]: { status: 200, body: [] },
}

const WITH_PIZZA = {
  ...SIGNED_IN,
  [`GET ${GROUP}/expenses`]: { status: 200, body: [PIZZA_SUMMARY] },
  [`GET ${GROUP}/balances`]: { status: 200, body: PIZZA_BALANCES },
  [`GET ${GROUP}/expenses/${PIZZA_ID}`]: { status: 200, body: PIZZA },
}

// A prévia de R$ 150,00 + 10% entre a Lia e a Ana (o Diego foi desmarcado)
const PREVIEW = {
  subtotal: 15000,
  fee: 1500,
  total: 16500,
  shares: [
    { memberId: YOU, consumption: 7500, fee: 750, total: 8250, paid: 16500, extraCents: 0 },
    { memberId: ANA, consumption: 7500, fee: 750, total: 8250, paid: 0, extraCents: 0 },
  ],
}

beforeEach(() => {
  window.localStorage.clear()
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

const continueButton = () => screen.getByRole('button', { name: 'Continuar' })

describe('lançar uma conta', () => {
  it('em passos: o valor com a taxa, quem pagou, como dividir, quem entra e o resumo', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...EMPTY_RACHA,
      [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW },
      [`POST ${GROUP}/expenses`]: { status: 201, body: { ...PIZZA, id: PIZZA_ID, description: 'Comanda', version: 1 } },
      [`POST ${GROUP}/expenses/${PIZZA_ID}/undo`]: { status: 204 },
    })
    start(`/rachas/${BAR.id}`)

    await user.click(await screen.findByRole('button', { name: 'Lançar a conta' }))
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/contas/nova`)
    expect(screen.getByText('PASSO 1 DE 4')).toBeInTheDocument()
    // No racha rápido, a taxa de 10% vem ligada
    expect(continueButton()).toBeDisabled()
    await user.type(screen.getByLabelText('Quanto deu a comanda?'), '150,00')
    expect(screen.getByRole('switch', { name: 'Taxa de serviço (10%)' })).toBeChecked()
    expect(screen.getByText('R$ 165,00')).toBeInTheDocument()
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Quem pagou?' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Você' })).toBeChecked()
    expect(screen.getByRole('radio', { name: /Cada um pagou a sua parte no caixa/ })).toBeInTheDocument()
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Como dividir os R$ 150,00?' })).toBeInTheDocument()
    // No rápido, o misto vem marcado, como na visão
    expect(screen.getByRole('radio', { name: /Misto/ })).toBeChecked()
    await user.click(screen.getByRole('radio', { name: /Por igual/ }))
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Quem entra na divisão?' })).toBeInTheDocument()
    expect(screen.getByText('R$ 50,00 pra cada um dos 3.')).toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: 'Diego' }))
    expect(screen.getByText('R$ 75,00 pra cada um dos 2.')).toBeInTheDocument()
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Confere a conta' })).toBeInTheDocument()
    expect(screen.getByText('RESUMO')).toBeInTheDocument()
    expect(screen.getByLabelText('O que foi?')).toHaveValue('Comanda')
    // O rápido não tem data: é sempre a do dia
    expect(screen.queryByLabelText('Quando foi?')).not.toBeInTheDocument()
    const shares = await screen.findByRole('heading', { name: 'Quem paga quanto' })
    expect(within(shares.parentElement!).getAllByText('R$ 82,50')).toHaveLength(2)
    expect(screen.getByText('pago por você')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Salvar conta' }))
    expect(await screen.findByText('Conta salva: Comanda.')).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}`)
    const saved = api.calls.find((c) => c.method === 'POST' && c.path === `${GROUP}/expenses`)!
    expect(saved.body).toEqual({
      description: 'Comanda',
      date: localToday(),
      subtotal: 15000,
      serviceFeeBasisPoints: 1000,
      split: { method: 'equal', participants: [YOU, ANA] },
      payment: { method: 'single', payer: YOU },
    })

    await user.click(screen.getByRole('button', { name: 'Desfazer' }))
    expect(await screen.findByText('Pronto, desfeito.')).toBeInTheDocument()
    expect(api.calls.find((c) => c.path === `${GROUP}/expenses/${PIZZA_ID}/undo`)!.body).toEqual({ version: 1 })
  })

  it('voltar volta um passo sem perder o que foi digitado', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '80')
    await user.click(continueButton())
    await screen.findByRole('heading', { name: 'Quem pagou?' })
    await user.click(screen.getByRole('radio', { name: 'Ana' }))
    await user.click(continueButton())
    await screen.findByRole('heading', { name: 'Como dividir os R$ 80,00?' })

    await user.click(screen.getByRole('button', { name: 'Voltar' }))
    expect(await screen.findByRole('heading', { name: 'Quem pagou?' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Ana' })).toBeChecked()
    await user.click(screen.getByRole('button', { name: 'Voltar' }))
    expect(await screen.findByLabelText('Quanto deu a comanda?')).toHaveValue('80')
    await user.click(screen.getByRole('button', { name: 'Voltar' }))
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
  })

  it('aberta no meio do fluxo (a página recarregou), começa do primeiro passo', async () => {
    mockApi({ ...EMPTY_RACHA })
    window.history.replaceState({ step: 'resumo' }, '', `/rachas/${BAR.id}/contas/nova`)
    render(<App />)
    expect(await screen.findByLabelText('Quanto deu a comanda?')).toBeInTheDocument()
    expect(window.history.state).toBeNull()
  })

  it('a porcentagem da taxa muda pelo "Mudar", de 0% a 30%', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '100')

    await user.click(screen.getByRole('button', { name: 'Mudar a porcentagem da taxa' }))
    const percent = screen.getByLabelText('Porcentagem da taxa')
    await user.clear(percent)
    await user.type(percent, '31')
    expect(screen.getByText('A taxa de serviço vai de 0% a 30%.')).toBeInTheDocument()
    expect(continueButton()).toBeDisabled()
    await user.clear(percent)
    await user.type(percent, '12,5')
    expect(screen.getByRole('switch', { name: 'Taxa de serviço (12,5%)' })).toBeChecked()
    expect(screen.getByText('R$ 112,50')).toBeInTheDocument()

    // Desligada, a taxa some do total
    await user.click(screen.getByRole('switch', { name: 'Taxa de serviço (12,5%)' }))
    expect(screen.getByText('R$ 100,00', { selector: '.tabular-nums.font-bold' })).toBeInTheDocument()
  })

  it('o valor errado explica como digitar', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    const field = await screen.findByLabelText('Quanto deu a comanda?')
    await user.type(field, '0')
    await user.tab()
    expect(screen.getByText('Digite um valor maior que zero, como 196,00.')).toBeInTheDocument()
    await user.clear(field)
    await user.type(field, '1000001')
    expect(screen.getByText('A conta pode ter até R$ 1.000.000,00.')).toBeInTheDocument()
  })

  it('com mais de uma pessoa pagando, a soma precisa bater com o total, com a taxa', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '100')
    await user.click(continueButton())
    await user.click(await screen.findByRole('radio', { name: /Mais de uma pessoa/ }))
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Quanto cada um pagou?' })).toBeInTheDocument()
    expect(screen.getByText('A soma tem que dar R$ 110,00, com a taxa. Quem não pagou nada fica em branco.')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Você'), '60')
    expect(screen.getByText('Falta R$ 50,00 pra fechar o total.')).toBeInTheDocument()
    expect(continueButton()).toBeDisabled()
    await user.type(screen.getByLabelText('Ana'), '60')
    expect(screen.getByText('Passou R$ 10,00 do total.')).toBeInTheDocument()
    await user.clear(screen.getByLabelText('Ana'))
    await user.type(screen.getByLabelText('Ana'), '50')
    expect(screen.getByText('Somando R$ 110,00 de R$ 110,00.')).toBeInTheDocument()
    expect(continueButton()).toBeEnabled()
  })

  it('por valores, os campos já vêm divididos e a soma precisa fechar o valor da conta', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '100')
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('radio', { name: /Valores/ }))
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Quanto cada um paga?' })).toBeInTheDocument()
    // R$ 100,00 por três: o centavo que sobra fica com quem lança
    expect(screen.getByLabelText('Você')).toHaveValue('33,34')
    expect(screen.getByLabelText('Ana')).toHaveValue('33,33')
    expect(continueButton()).toBeEnabled()
    await user.clear(screen.getByLabelText('Ana'))
    await user.type(screen.getByLabelText('Ana'), '30,33')
    expect(screen.getByText('Faltam R$ 3,00 pra fechar a conta.')).toBeInTheDocument()
    expect(continueButton()).toBeDisabled()
  })

  it('por porcentagem, a soma precisa dar 100%', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '100')
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('radio', { name: /Porcentagem/ }))
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Qual a parte de cada um?' })).toBeInTheDocument()
    expect(screen.getByText('Somando 100% de 100%.')).toBeInTheDocument()
    await user.clear(screen.getByLabelText('Diego'))
    await user.type(screen.getByLabelText('Diego'), '24')
    expect(screen.getByText('As porcentagens somam 90,67%. Precisam somar 100%.')).toBeInTheDocument()
    expect(continueButton()).toBeDisabled()
  })

  it('por partes, cada um ganha ou perde partes, e 0 fica fora da divisão', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '120')
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('radio', { name: /Partes/ }))
    await user.click(continueButton())

    expect(await screen.findByRole('heading', { name: 'Quantas partes cada um paga?' })).toBeInTheDocument()
    expect(screen.getByText('3 partes no total.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Uma parte a mais pra Você' }))
    expect(screen.getByText('4 partes no total.')).toBeInTheDocument()
    expect(screen.getByText('R$ 60,00')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Uma parte a menos pra Diego' }))
    expect(screen.getByText('fora da divisão')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Uma parte a menos pra Diego' })).toBeDisabled()
  })

  it('o resumo compara com a divisão por igual', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...EMPTY_RACHA })
    // A prévia da divisão escolhida (por igual entre a Lia e a Ana) e a de todo mundo por igual
    api.set(`POST ${GROUP}/expenses/preview`, (body) => {
      const everyone = (body as { split: { participants?: string[] } }).split.participants?.length === 3
      return everyone
        ? {
            status: 200,
            body: {
              ...PREVIEW,
              shares: [YOU, ANA, DIEGO].map((memberId, i) => ({ memberId, consumption: 5000, fee: 500, total: 5500, paid: i === 0 ? 16500 : 0, extraCents: 0 })),
            },
          }
        : { status: 200, body: PREVIEW }
    })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '150')
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('radio', { name: /Por igual/ }))
    await user.click(continueButton())
    await user.click(await screen.findByRole('checkbox', { name: 'Diego' }))
    await user.click(continueButton())

    await user.click(await screen.findByRole('button', { name: 'Comparar com divisão igual' }))
    expect(await screen.findAllByText('Por igual pagaria R$ 55,00')).toHaveLength(3)
    expect(screen.getAllByText('R$ 27,50 a menos')).toHaveLength(2)
    expect(screen.getByText('R$ 55,00 a mais')).toBeInTheDocument()
  })

  it('um erro da API no resumo aparece e não deixa salvar', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA, [`POST ${GROUP}/expenses/preview`]: { status: 400, body: { error: 'Essa pessoa não está no racha.' } } })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '150')
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))

    expect(await screen.findByText('Essa pessoa não está no racha.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Salvar conta' })).toBeDisabled()
  })

  it('no racha fixo, não tem taxa ligada nem "cada um no caixa", e o resumo pergunta a data', async () => {
    const user = userEvent.setup()
    const trip = { ...BAR, kind: 'ongoing' as const, name: 'Viagem' }
    mockApi({
      ...EMPTY_RACHA,
      [`GET ${GROUP}`]: { status: 200, body: trip },
      [`POST ${GROUP}/expenses/preview`]: { status: 200, body: { ...PREVIEW, fee: 0, total: 15000 } },
    })
    start(`/rachas/${BAR.id}/contas/nova`)
    await user.type(await screen.findByLabelText('Quanto foi a despesa?'), '150')
    expect(screen.getByRole('switch', { name: 'Taxa de serviço (10%)' })).not.toBeChecked()
    await user.click(continueButton())
    await screen.findByRole('heading', { name: 'Quem pagou?' })
    expect(screen.queryByRole('radio', { name: /Cada um pagou/ })).not.toBeInTheDocument()
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))

    expect(await screen.findByRole('heading', { name: 'Confere a despesa' })).toBeInTheDocument()
    expect(screen.getByLabelText('O que foi?')).toHaveValue('Despesa')
    expect(screen.getByLabelText('Quando foi?')).toHaveValue(localToday())
    expect(screen.getByRole('button', { name: 'Salvar despesa' })).toBeInTheDocument()
  })
})

describe('por itens e misto', () => {
  async function toMethod(user: ReturnType<typeof userEvent.setup>, value: string, method: RegExp | null) {
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), value)
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    if (method) await user.click(await screen.findByRole('radio', { name: method }))
    await user.click(continueButton())
  }

  it('por itens: cada item vai para quem consumiu, e a conta só fecha quando os itens somam o valor', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...EMPTY_RACHA, [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW } })
    start(`/rachas/${BAR.id}/contas/nova`)
    await toMethod(user, '100', /Por itens/)

    expect(await screen.findByRole('heading', { name: 'O que veio na conta?' })).toBeInTheDocument()
    // Já abre com uma linha de item
    await user.type(screen.getByLabelText('Nome do item 1'), 'Porção')
    await user.type(screen.getByLabelText('Valor do item 1'), '40')
    expect(screen.getByText('Toque em quem consumiu.')).toBeInTheDocument()
    expect(screen.getByText('Falta marcar quem consumiu Porção.')).toBeInTheDocument()
    const porcao = screen.getByRole('group', { name: 'Quem consumiu Porção' })
    for (const name of ['Você', 'Ana', 'Diego']) await user.click(within(porcao).getByRole('button', { name }))
    expect(within(porcao).getByRole('button', { name: 'Ana' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByText('R$ 13,33 pra cada um dos 3; você paga 1 centavo a mais.')).toBeInTheDocument()
    expect(screen.getByText('Falta anotar R$ 60,00 pra fechar a conta.')).toBeInTheDocument()
    expect(continueButton()).toBeDisabled()

    await user.click(screen.getByRole('button', { name: '+ Adicionar item' }))
    await user.type(screen.getByLabelText('Nome do item 2'), 'Balde')
    await user.type(screen.getByLabelText('Valor do item 2'), '70')
    await user.click(within(screen.getByRole('group', { name: 'Quem consumiu Balde' })).getByRole('button', { name: 'Diego' }))
    expect(screen.getByText('Tudo pra Diego.')).toBeInTheDocument()
    expect(screen.getByText('Os itens passam R$ 10,00 do valor da conta.')).toBeInTheDocument()
    await user.clear(screen.getByLabelText('Valor do item 2'))
    await user.type(screen.getByLabelText('Valor do item 2'), '60')
    expect(screen.getByText('Anotado: R$ 100,00 de R$ 100,00.')).toBeInTheDocument()
    // Uma linha toda em branco não atrapalha
    await user.click(screen.getByRole('button', { name: '+ Adicionar item' }))
    expect(continueButton()).toBeEnabled()
    await user.click(continueButton())

    await screen.findByRole('heading', { name: 'Quem paga quanto' })
    const preview = api.calls.find((c) => c.path === `${GROUP}/expenses/preview`)!
    expect((preview.body as { split: unknown }).split).toEqual({
      method: 'items',
      items: [
        { description: 'Porção', cents: 4000, consumers: [YOU, ANA, DIEGO] },
        { description: 'Balde', cents: 6000, consumers: [DIEGO] },
      ],
    })
    // As notas do protótipo: quantos itens cada um consumiu
    expect(screen.getAllByText('1 item')).toHaveLength(2)
  })

  it('tirar um item tira a linha', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await toMethod(user, '100', /Por itens/)
    await user.type(await screen.findByLabelText('Nome do item 1'), 'Porção')
    await user.click(screen.getByRole('button', { name: 'Tirar Porção' }))
    expect(screen.queryByLabelText('Nome do item 1')).not.toBeInTheDocument()
    expect(screen.getByText('Falta anotar R$ 100,00 pra fechar a conta.')).toBeInTheDocument()
  })

  it('misto: quem marca anota o que consumiu, e o resto é dividido entre quem não marcou', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...EMPTY_RACHA, [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW } })
    start(`/rachas/${BAR.id}/contas/nova`)
    await toMethod(user, '196', null)

    expect(await screen.findByRole('heading', { name: 'Alguém vai pagar só o que consumiu?' })).toBeInTheDocument()
    expect(screen.getByText('Resto pra dividir: R$ 196,00 entre 3 pessoas.')).toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: 'Ana' }))
    // Marcar já abre a linha do primeiro item
    await user.type(screen.getByLabelText('Item 1 de Ana'), '2 refrigerantes')
    await user.type(screen.getByLabelText('Valor do item 1 de Ana'), '16')
    expect(screen.getByText('Total: R$ 16,00')).toBeInTheDocument()
    expect(screen.getByText('Resto pra dividir: R$ 180,00 entre 2 pessoas.')).toBeInTheDocument()

    // O Diego só passou o cartão: marcado e sem item, não consumiu nada
    await user.click(screen.getByRole('checkbox', { name: 'Diego' }))
    await user.click(screen.getByRole('button', { name: 'Tirar o item 1 de Diego' }))
    expect(screen.getByRole('checkbox', { name: 'Diego' })).toHaveAccessibleDescription('não consumiu nada')
    expect(screen.getByRole('checkbox', { name: 'Ana' })).toHaveAccessibleDescription('paga só o que consumiu')
    expect(screen.getByText('Resto pra dividir: R$ 180,00 entre 1 pessoa.')).toBeInTheDocument()
    await user.click(continueButton())

    await screen.findByRole('heading', { name: 'Quem paga quanto' })
    const preview = api.calls.find((c) => c.path === `${GROUP}/expenses/preview`)!
    expect((preview.body as { split: unknown }).split).toEqual({
      method: 'mixed',
      ownItems: { [ANA]: [{ description: '2 refrigerantes', cents: 1600 }], [DIEGO]: [] },
      division: [YOU],
    })
  })

  it('misto: o que foi consumido não pode passar do valor da conta', async () => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA })
    start(`/rachas/${BAR.id}/contas/nova`)
    await toMethod(user, '50', null)
    await user.click(await screen.findByRole('checkbox', { name: 'Ana' }))
    await user.type(screen.getByLabelText('Valor do item 1 de Ana'), '60')
    expect(screen.getByText('O que foi consumido passa R$ 10,00 do valor da conta.')).toBeInTheDocument()
    expect(continueButton()).toBeDisabled()
  })

  it('a tela da conta mostra os itens num "Ver os itens", e editar abre com os itens preenchidos', async () => {
    const user = userEvent.setup()
    const comanda: Expense = {
      ...PIZZA,
      description: 'Comanda',
      split: {
        method: 'items',
        items: [
          { description: 'Porção', cents: 4000, consumers: [YOU, ANA, DIEGO] },
          { description: 'Balde', cents: 5000, consumers: [DIEGO] },
        ],
      },
      shares: [
        { memberId: YOU, consumption: 1334, fee: 0, total: 1334, paid: 9000, extraCents: 1 },
        { memberId: ANA, consumption: 1333, fee: 0, total: 1333, paid: 0, extraCents: 0 },
        { memberId: DIEGO, consumption: 6333, fee: 0, total: 6333, paid: 0, extraCents: 0 },
      ],
    }
    mockApi({ ...WITH_PIZZA, [`GET ${GROUP}/expenses/${PIZZA_ID}`]: { status: 200, body: comanda } })
    start(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    expect(await screen.findByText('2 itens')).toBeInTheDocument()
    expect(screen.getByText('1 item · 1 centavo a mais')).toBeInTheDocument()
    expect(screen.queryByText('Balde')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Ver os itens' }))
    expect(screen.getByText('Balde')).toBeInTheDocument()
    expect(screen.getByText('Você, Ana e Diego')).toBeInTheDocument()
    expect(screen.getByText('R$ 50,00')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Editar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    expect(await screen.findByRole('radio', { name: /Por itens/ })).toBeChecked()
    await user.click(continueButton())
    expect(await screen.findByLabelText('Nome do item 2')).toHaveValue('Balde')
    expect(screen.getByLabelText('Valor do item 1')).toHaveValue('40,00')
    expect(within(screen.getByRole('group', { name: 'Quem consumiu Balde' })).getByRole('button', { name: 'Diego' })).toHaveAttribute(
      'aria-pressed',
      'true',
    )
  })

  it('no misto, a tela da conta explica o resto, e editar volta com quem não consumiu nada', async () => {
    const user = userEvent.setup()
    const comanda: Expense = {
      ...PIZZA,
      description: 'Comanda',
      split: { method: 'mixed', ownItems: { [ANA]: [{ description: '2 refrigerantes', cents: 1600 }] }, division: [YOU] },
      shares: [
        { memberId: YOU, consumption: 7400, fee: 0, total: 7400, paid: 9000, extraCents: 0 },
        { memberId: ANA, consumption: 1600, fee: 0, total: 1600, paid: 0, extraCents: 0 },
      ],
    }
    mockApi({ ...WITH_PIZZA, [`GET ${GROUP}/expenses/${PIZZA_ID}`]: { status: 200, body: comanda } })
    start(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    expect(await screen.findByText('só o que consumiu')).toBeInTheDocument()
    expect(screen.getByText('na divisão')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Ver os itens' }))
    expect(screen.getByText('2 refrigerantes')).toBeInTheDocument()
    expect(screen.getByText('O resto, R$ 74,00, foi dividido por igual entre Você.')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Editar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    expect(await screen.findByLabelText('Valor do item 1 de Ana')).toHaveValue('16,00')
    expect(screen.getByRole('checkbox', { name: 'Diego' })).toHaveAccessibleDescription('não consumiu nada')
    expect(screen.getByRole('checkbox', { name: 'Você' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Você' })).toHaveAccessibleDescription('entra na divisão')
  })
})

describe('a tela do racha com contas', () => {
  it('o resumo mostra o seu saldo e o de cada pessoa', async () => {
    mockApi({ ...WITH_PIZZA })
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('A conta, sem treta.')).toBeInTheDocument()
    expect(screen.getByText('Você pagou R$ 90,00. Falta voltar:')).toBeInTheDocument()
    expect(screen.getByText('R$ 60,00')).toBeInTheDocument()
    expect(screen.getByText('recebe R$ 60,00')).toBeInTheDocument()
    expect(screen.getAllByText('deve R$ 30,00')).toHaveLength(2)
    expect(screen.getByRole('button', { name: 'Lançar outra conta' })).toBeInTheDocument()
  })

  it('quem deve vê quanto, e com tudo zerado o resumo diz que está tudo certo', async () => {
    const owing = [
      { memberId: YOU, paid: 0, consumed: 3000, balance: -3000 },
      { memberId: ANA, paid: 9000, consumed: 3000, balance: 6000 },
      { memberId: DIEGO, paid: 0, consumed: 3000, balance: -3000 },
    ]
    const api = mockApi({ ...WITH_PIZZA, [`GET ${GROUP}/balances`]: { status: 200, body: owing } })
    const { unmount } = start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Você deve:')).toBeInTheDocument()
    unmount()

    api.set(`GET ${GROUP}/balances`, { status: 200, body: PIZZA_BALANCES.map((b) => ({ ...b, balance: 0 })) })
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Tudo certo.')).toBeInTheDocument()
    expect(screen.getAllByText('em dia')).toHaveLength(3)
  })

  it('a aba Contas lista cada conta, e cada uma abre a tela dela', async () => {
    const user = userEvent.setup()
    mockApi({ ...WITH_PIZZA })
    start(`/rachas/${BAR.id}/contas`)
    const card = await screen.findByRole('button', { name: /Pizza/ })
    expect(card).toHaveTextContent('R$ 90,00')
    expect(card).toHaveTextContent('pago por você · lançada por você · hoje')

    await user.click(card)
    expect(await screen.findByRole('heading', { name: 'Pizza' })).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    expect(screen.getByText('Lançada por você · hoje')).toBeInTheDocument()
    expect(screen.getAllByText('R$ 30,00')).toHaveLength(3)
  })

  it('o início mostra quantas contas o racha tem e o seu saldo', async () => {
    mockApi({
      ...SIGNED_IN,
      'GET /api/groups': {
        status: 200,
        body: [
          { ...SUMMARIES[0], expenses: 1, yourBalance: 6000 },
          { ...SUMMARIES[1], expenses: 2, yourBalance: -1550 },
        ],
      },
    })
    start('/')
    expect(await screen.findByRole('button', { name: /Bar do Zé/ })).toHaveTextContent('3 pessoas · 1 conta')
    expect(screen.getByText('Você recebe R$ 60,00')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Viagem de fim de ano/ })).toHaveTextContent('3 pessoas · 2 despesas')
    expect(screen.getByText('Você deve R$ 15,50')).toBeInTheDocument()
  })
})

describe('editar e apagar', () => {
  it('apagar pede confirmação, volta para as contas e dá para desfazer', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...WITH_PIZZA,
      [`DELETE ${GROUP}/expenses/${PIZZA_ID}?version=1`]: { status: 200, body: { version: 2, undoUntil: new Date().toISOString() } },
      [`POST ${GROUP}/expenses/${PIZZA_ID}/undo`]: { status: 200, body: { ...PIZZA, version: 3 } },
    })
    start(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    await user.click(await screen.findByRole('button', { name: 'Apagar' }))
    expect(screen.getByText('Apagar Pizza?')).toBeInTheDocument()
    expect(screen.getByText('O saldo de todo mundo do racha muda, e a mudança fica no histórico.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sim, apagar' }))

    expect(await screen.findByText('Conta apagada: Pizza.')).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/contas`)
    await user.click(screen.getByRole('button', { name: 'Desfazer' }))
    expect(await screen.findByText('Pronto, desfeito.')).toBeInTheDocument()
    expect(api.calls.find((c) => c.path.endsWith('/undo'))!.body).toEqual({ version: 2 })
  })

  it('editar abre o fluxo já preenchido e salva com a versão que a pessoa viu', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...WITH_PIZZA,
      [`POST ${GROUP}/expenses/preview`]: { status: 200, body: { ...PREVIEW, subtotal: 9500, fee: 0, total: 9500 } },
      [`PUT ${GROUP}/expenses/${PIZZA_ID}`]: { status: 200, body: { ...PIZZA, total: 9500, version: 2, undoUntil: new Date().toISOString() } },
    })
    start(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    await user.click(await screen.findByRole('button', { name: 'Editar' }))

    expect(await screen.findByText('Editar conta')).toBeInTheDocument()
    const value = screen.getByLabelText('Quanto deu a comanda?')
    expect(value).toHaveValue('90,00')
    expect(screen.getByRole('switch', { name: 'Taxa de serviço (10%)' })).not.toBeChecked()
    await user.clear(value)
    await user.type(value, '95')
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    // Todo mundo continua marcado, como estava
    expect(await screen.findByRole('checkbox', { name: 'Diego' })).toBeChecked()
    await user.click(continueButton())
    await user.click(await screen.findByRole('button', { name: 'Salvar mudanças' }))

    expect(await screen.findByText('Conta atualizada: Pizza.')).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/contas`)
    const put = api.calls.find((c) => c.method === 'PUT')!
    expect(put.body).toMatchObject({ subtotal: 9500, version: 1, date: PIZZA.date, split: { method: 'equal', participants: [YOU, ANA, DIEGO] } })
  })

  it('se a conta mudou no meio da edição, avisa e abre a conta como ela ficou', async () => {
    const user = userEvent.setup()
    mockApi({
      ...WITH_PIZZA,
      [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW },
      [`PUT ${GROUP}/expenses/${PIZZA_ID}`]: { status: 409, body: { error: 'Essa conta mudou enquanto você editava. Veja como ela ficou.' } },
    })
    start(`/rachas/${BAR.id}/contas/${PIZZA_ID}/editar`)
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Continuar' }))
    await user.click(await screen.findByRole('button', { name: 'Salvar mudanças' }))

    expect(await screen.findByText('Essa conta mudou enquanto você editava. Veja como ela ficou.')).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    expect(screen.getByRole('heading', { name: 'Pizza' })).toBeInTheDocument()
  })

  it('quem não lançou e não é admin vê a conta, mas não muda', async () => {
    mockApi({ ...WITH_PIZZA, [`GET ${GROUP}/expenses/${PIZZA_ID}`]: { status: 200, body: { ...PIZZA, canEdit: false, createdById: ANA } } })
    start(`/rachas/${BAR.id}/contas/${PIZZA_ID}`)
    expect(await screen.findByText('Só quem lançou ou um admin muda essa conta.')).toBeInTheDocument()
    expect(screen.getByText('Lançada por Ana · hoje')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Apagar' })).not.toBeInTheDocument()
  })
})

describe('acessibilidade das telas das contas', () => {
  async function stepThrough(user: ReturnType<typeof userEvent.setup>, steps: number) {
    await user.type(await screen.findByLabelText('Quanto deu a comanda?'), '150')
    for (let i = 0; i < steps; i++) await user.click(await screen.findByRole('button', { name: 'Continuar' }))
  }

  it.each([
    ['o valor', 0, null],
    ['quem pagou', 1, null],
    ['como dividir', 2, null],
    ['o misto', 3, null],
    ['o resumo', 4, null],
    ['quem entra', 3, /Por igual/],
    ['por itens', 3, /Por itens/],
    ['valores', 3, /Valores/],
    ['porcentagem', 3, /Porcentagem/],
    ['partes', 3, /Partes/],
  ])('o passo %s não tem violações da WCAG 2.2 AA', async (_, steps, method) => {
    const user = userEvent.setup()
    mockApi({ ...EMPTY_RACHA, [`POST ${GROUP}/expenses/preview`]: { status: 200, body: PREVIEW } })
    const { container } = start(`/rachas/${BAR.id}/contas/nova`)
    if (method) {
      await stepThrough(user, 2)
      await user.click(screen.getByRole('radio', { name: method }))
      await user.click(continueButton())
    } else {
      await stepThrough(user, steps)
    }
    if (steps === 4) await screen.findByRole('heading', { name: 'Quem paga quanto' })
    expect(await axeViolations(container)).toEqual([])
  })

  it.each([
    ['o resumo com saldos', `/rachas/${BAR.id}`],
    ['a lista de contas', `/rachas/${BAR.id}/contas`],
    ['a tela da conta', `/rachas/${BAR.id}/contas/${PIZZA_ID}`],
  ])('%s não tem violações da WCAG 2.2 AA', async (_, path) => {
    mockApi({ ...WITH_PIZZA })
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    await screen.findAllByText(/R\$ 90,00|Pizza/)
    expect(await axeViolations(container)).toEqual([])
  })
})
