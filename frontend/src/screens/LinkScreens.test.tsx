import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../App.tsx'
import { BAR, BAR_HISTORY, EMPTY_SETTLEMENT, LIA, mockApi } from '../test/api-mock.ts'
import { axeViolations } from '../test/axe.ts'

const YOU = BAR.you
const ALINE = BAR.members[1].id
const DIEGO = BAR.members[2].id
const GROUP = `/api/groups/${BAR.id}`
const TOKEN = 'codigo-do-link-1234567'
const LINK = { url: `https://racha.teste/r/${TOKEN}`, enabled: true, expiresAt: null, expired: false, canChange: true, canRenew: false }
const PAYLOAD = '00020126360014BR.GOV.BCB.PIX0114+5511987654321520400005303986540530.005802BR5903LIA6006BRASIL62070503***6304ABCD'

const PEOPLE = BAR.members.map((m) => ({ id: m.id, name: m.name }))

// O Bar do Zé visto pelo link: a Aline deve R$ 30,00 à Lia, e o Diego já pagou R$ 20,00
const VIEW = {
  name: 'Bar do Zé',
  kind: 'quick',
  status: 'open',
  expiresAt: null,
  pending: 3000,
  people: PEOPLE,
  debts: [{ from: ALINE, to: YOU, amount: 3000, receiverHasPix: true }],
  payments: [{ from: DIEGO, to: YOU, amount: 2000 }],
  tab: null,
}

const ANONYMOUS = { 'GET /api/me': { status: 401 } }

function settingsRoutes(link: unknown) {
  return {
    'GET /api/me': { status: 200, body: LIA },
    [`GET ${GROUP}`]: { status: 200, body: BAR },
    [`GET ${GROUP}/history`]: { status: 200, body: BAR_HISTORY },
    [`GET ${GROUP}/settlement`]: { status: 200, body: EMPTY_SETTLEMENT },
    [`GET ${GROUP}/link`]: { status: 200, body: link },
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

describe('o link de consulta na engrenagem', () => {
  it('quem administra liga, desliga e copia o link, e vê como quem recebe o link', async () => {
    const user = userEvent.setup()
    const writeText = vi.fn(async () => undefined)
    vi.stubGlobal('navigator', { ...navigator, clipboard: { writeText } })
    const api = mockApi({ ...settingsRoutes(LINK), [`PATCH ${GROUP}/link`]: { status: 204 }, ...{ [`GET /api/links/${TOKEN}`]: { status: 200, body: VIEW } } })
    start(`/rachas/${BAR.id}/configuracoes`)

    const toggle = await screen.findByRole('switch', { name: 'Link de consulta' })
    expect(toggle).toHaveAttribute('aria-checked', 'true')
    expect(screen.getByText('Vale até 7 dias depois de o racha encerrar.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Copiar link' }))
    expect(writeText).toHaveBeenCalledWith(LINK.url)
    expect(screen.getByRole('button', { name: 'Link copiado!' })).toBeInTheDocument()

    await user.click(toggle)
    expect(await screen.findByText('Desligado: ninguém consegue abrir.')).toBeInTheDocument()
    expect(api.calls.find((c) => c.method === 'PATCH')!.body).toEqual({ enabled: false })
    await user.click(toggle)
    await user.click(await screen.findByRole('button', { name: 'Ver como quem recebe o link' }))
    expect(window.location.pathname).toBe(`/r/${TOKEN}`)
  })

  it('para quem não administra, a chave fica travada; no fixo, quem administra renova', async () => {
    const user = userEvent.setup()
    mockApi(settingsRoutes({ ...LINK, canChange: false }))
    const { unmount } = start(`/rachas/${BAR.id}/configuracoes`)
    expect(await screen.findByRole('switch', { name: 'Link de consulta' })).toBeDisabled()
    expect(screen.getAllByText('Só quem administra o racha muda isso.').length).toBeGreaterThan(0)
    unmount()

    const expiresAt = new Date(2027, 0, 4, 12).toISOString()
    const api = mockApi({
      ...settingsRoutes({ ...LINK, expiresAt: new Date(2026, 11, 1, 12).toISOString(), expired: true, canRenew: true }),
      [`POST ${GROUP}/link/renew`]: { status: 200, body: { ...LINK, expiresAt, canRenew: true } },
    })
    start(`/rachas/${BAR.id}/configuracoes`)
    expect(await screen.findByText('Venceu em 01/12.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Renovar o link por mais 30 dias' }))
    expect(await screen.findByText('Vale até 04/01.')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path.endsWith('/link/renew'))).toBe(true)
  })
})

describe('trocar o link de consulta', () => {
  const NEW_URL = LINK.url.replace(TOKEN, 'novo'.padEnd(22, 'x'))

  it('quem administra gera um link novo, depois de confirmar que o antigo para de funcionar', async () => {
    const user = userEvent.setup()
    const writeText = vi.fn(async () => undefined)
    vi.stubGlobal('navigator', { ...navigator, clipboard: { writeText } })
    const api = mockApi({ ...settingsRoutes(LINK), [`POST ${GROUP}/link/replace`]: { status: 200, body: { ...LINK, url: NEW_URL } } })
    start(`/rachas/${BAR.id}/configuracoes`)
    await user.click(await screen.findByRole('button', { name: 'Copiar link' }))
    await user.click(screen.getByRole('button', { name: 'Gerar link de consulta novo' }))
    expect(screen.getByText(/O antigo para de funcionar pra todo mundo/)).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST')).toBe(false)
    await user.click(screen.getByRole('button', { name: 'Sim, gerar outro' }))

    expect(await screen.findByText('Link novo gerado. O antigo parou de funcionar.')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path.endsWith('/link/replace'))).toBe(true)
    // O botão volta a "Copiar link", e copia o novo
    await user.click(screen.getByRole('button', { name: 'Copiar link' }))
    expect(writeText).toHaveBeenLastCalledWith(NEW_URL)
  })

  it('dá pra desistir, e uma falha aparece sem perder o link', async () => {
    const user = userEvent.setup()
    mockApi({ ...settingsRoutes(LINK), [`POST ${GROUP}/link/replace`]: { status: 500 } })
    start(`/rachas/${BAR.id}/configuracoes`)
    await user.click(await screen.findByRole('button', { name: 'Gerar link de consulta novo' }))
    await user.click(screen.getByRole('button', { name: 'Cancelar' }))
    expect(screen.queryByText(/O antigo para de funcionar pra todo mundo/)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Gerar link de consulta novo' }))
    await user.click(screen.getByRole('button', { name: 'Sim, gerar outro' }))
    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Copiar link' })).toBeInTheDocument()
  })

  it('quem não administra não vê o botão', async () => {
    mockApi(settingsRoutes({ ...LINK, canChange: false }))
    start(`/rachas/${BAR.id}/configuracoes`)
    expect(await screen.findByRole('switch', { name: 'Link de consulta' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Gerar link de consulta novo' })).not.toBeInTheDocument()
  })
})

describe('a página do link, sem login', () => {
  it('avisa quem vai pagar que a chave de quem recebe mudou há pouco tempo', async () => {
    const user = userEvent.setup()
    const entry = { to: YOU, amount: 3000, type: 'phone', masked: 'Celular · (11) •••••-4321', payload: PAYLOAD }
    mockApi({
      ...ANONYMOUS,
      [`GET /api/links/${TOKEN}`]: { status: 200, body: VIEW },
      [`GET /api/links/${TOKEN}/pix/${ALINE}`]: { status: 200, body: [{ ...entry, changedAt: new Date(Date.now() - 86_400_000).toISOString() }] },
    })
    start(`/r/${TOKEN}`)

    await user.click(await screen.findByRole('button', { name: 'Aline' }))

    expect(await screen.findByRole('note')).toHaveTextContent(
      'A chave Pix de Lia mudou ontem. Confira o nome de quem recebe no app do banco antes de pagar.',
    )
  })

  it('mostra quem deve quanto e, depois do "Quem é você?", o Pix com o valor certo; o aparelho lembra', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...ANONYMOUS,
      [`GET /api/links/${TOKEN}`]: { status: 200, body: VIEW },
      [`GET /api/links/${TOKEN}/pix/${ALINE}`]: { status: 200, body: [{ to: YOU, amount: 3000, type: 'phone', masked: 'Celular · (11) •••••-4321', payload: PAYLOAD }] },
    })
    const { unmount } = start(`/r/${TOKEN}`)

    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
    expect(screen.getByText('Falta acertar R$ 30,00.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Quem deve quanto' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Já pagaram' })).toBeInTheDocument()
    // Antes de escolher, nenhum Pix é buscado
    expect(api.calls.some((c) => c.path.includes('/pix/'))).toBe(false)
    await user.click(screen.getByRole('button', { name: 'Aline' }))

    expect(await screen.findByRole('img', { name: 'QR code do Pix de R$ 30,00 pra Lia' })).toBeInTheDocument()
    expect(screen.getByText('Aline', { selector: 'strong' })).toBeInTheDocument()
    expect(screen.getByText(PAYLOAD)).toBeInTheDocument()
    expect(screen.getByText('Depois do pagamento, Lia marca como pago no app.')).toBeInTheDocument()
    unmount()

    // Abrindo de novo, o aparelho lembra quem é
    start(`/r/${TOKEN}`)
    expect(await screen.findByRole('img', { name: /QR code do Pix/ })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Não é você? Trocar' }))
    expect(screen.getByRole('group', { name: 'Quem é você?' })).toBeInTheDocument()
  })

  it('sem a chave de quem recebe, avisa para combinar; quem não deve nada vê isso', async () => {
    const user = userEvent.setup()
    mockApi({
      ...ANONYMOUS,
      [`GET /api/links/${TOKEN}`]: { status: 200, body: VIEW },
      [`GET /api/links/${TOKEN}/pix/${ALINE}`]: { status: 200, body: [] },
      [`GET /api/links/${TOKEN}/pix/${DIEGO}`]: { status: 200, body: [] },
    })
    start(`/r/${TOKEN}`)
    await user.click(await screen.findByRole('button', { name: 'Aline' }))
    expect(await screen.findByText('Lia ainda não cadastrou a chave Pix. Combine o pagamento direto.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Não é você? Trocar' }))
    await user.click(screen.getByRole('button', { name: 'Diego' }))
    expect(await screen.findByText('Você não deve nada aqui.')).toBeInTheDocument()
  })

  it('com a comanda aberta e nada fechado, mostra os pedidos e diz que a conta ainda não fechou', async () => {
    mockApi({
      ...ANONYMOUS,
      [`GET /api/links/${TOKEN}`]: {
        status: 200,
        body: { ...VIEW, pending: 0, debts: [], payments: [], tab: { orders: [{ description: 'Balde', amount: 4500, consumers: [ALINE, DIEGO] }], total: 4500, openedById: YOU } },
      },
    })
    start(`/r/${TOKEN}`)
    expect(await screen.findByText('Comanda aberta por Lia.')).toBeInTheDocument()
    expect(screen.getByText('Aline, Diego')).toBeInTheDocument()
    expect(screen.getByText('A conta ainda não fechou. Quando fecharem, aparece aqui quanto cada um deve, com o Pix.')).toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Quem é você?' })).not.toBeInTheDocument()
  })

  it('um link desligado ou vencido avisa', async () => {
    mockApi({ ...ANONYMOUS, [`GET /api/links/${TOKEN}`]: { status: 404, body: { error: 'Esse link não vale mais. Peça um link novo para alguém do racha.' } } })
    start(`/r/${TOKEN}`)
    expect(await screen.findByRole('heading', { name: 'Esse link não vale mais' })).toBeInTheDocument()
    expect(screen.getByText('Esse link não vale mais. Peça um link novo para alguém do racha.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Tentar de novo' })).not.toBeInTheDocument()
  })

  it.each([
    ['sem internet', 'offline' as const, 'Não deu pra falar com o Racha. Confere a internet e tente de novo.'],
    ['com muitas tentativas', { status: 429, body: { error: 'Muitas tentativas seguidas.' } }, 'Muitas tentativas seguidas.'],
  ])('%s, o link não é dado como vencido, e dá pra tentar de novo', async (_, failure, message) => {
    const user = userEvent.setup()
    const api = mockApi({ ...ANONYMOUS, [`GET /api/links/${TOKEN}`]: failure })
    start(`/r/${TOKEN}`)
    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Não deu pra abrir o link' })).toBeInTheDocument()

    api.set(`GET /api/links/${TOKEN}`, { status: 200, body: VIEW })
    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }))
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
  })

  it('se a busca do Pix falha, mostra o motivo em vez de dizer que falta a chave, e dá pra tentar de novo', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...ANONYMOUS,
      [`GET /api/links/${TOKEN}`]: { status: 200, body: VIEW },
      [`GET /api/links/${TOKEN}/pix/${ALINE}`]: { status: 429, body: { error: 'Muitas tentativas seguidas.' } },
    })
    start(`/r/${TOKEN}`)
    await user.click(await screen.findByRole('button', { name: 'Aline' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Muitas tentativas seguidas.')
    expect(screen.queryByText(/ainda não cadastrou a chave Pix/)).not.toBeInTheDocument()

    api.set(`GET /api/links/${TOKEN}/pix/${ALINE}`, {
      status: 200,
      body: [{ to: YOU, amount: 3000, type: 'phone', masked: 'Celular · (11) •••••-4321', payload: PAYLOAD }],
    })
    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }))
    expect(await screen.findByRole('img', { name: 'QR code do Pix de R$ 30,00 pra Lia' })).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('acessibilidade do link de consulta', () => {
  it.each([
    ['a página do link', `/r/${TOKEN}`, { ...ANONYMOUS, [`GET /api/links/${TOKEN}`]: { status: 200, body: VIEW } }],
    ['a engrenagem com o link', `/rachas/${BAR.id}/configuracoes`, settingsRoutes(LINK)],
  ])('%s não tem violações da WCAG 2.2 AA', async (_, path, routes) => {
    mockApi(routes)
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    await screen.findAllByText(/Bar do Zé|Link de consulta/)
    expect(await axeViolations(container)).toEqual([])
  })
})
