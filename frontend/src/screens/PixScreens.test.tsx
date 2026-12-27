import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../App.tsx'
import type { Settlement } from '../api/settlement.ts'
import { localToday } from '../money.ts'
import { rememberPendingPix } from '../session/pendingPix.ts'
import { BAR, BAR_HISTORY, EMPTY_SETTLEMENT, EMPTY_TAB, LIA, mockApi } from '../test/api-mock.ts'
import { axeViolations } from '../test/axe.ts'
import { signInWithCode } from '../test/sign-in.ts'

// O Bar do Zé: a Lia (você, admin), a Aline e o Diego (sem conta)
const YOU = BAR.you
const ALINE = BAR.members[1].id
const DIEGO = BAR.members[2].id
const GROUP = `/api/groups/${BAR.id}`
const PAYLOAD = '00020126360014BR.GOV.BCB.PIX0114+5511987654321520400005303986540530.005802BR5903LIA6006BRASIL62070503***6304ABCD'
const LINK = { url: 'https://racha.teste/r/codigo-do-link-12345', enabled: true, expiresAt: null, expired: false, canChange: true, canRenew: false }

const PIZZA = {
  id: '0193f0b2-0000-7000-8000-0000000000c1',
  description: 'Pizza',
  date: localToday(),
  total: 9000,
  createdById: ALINE,
  paymentMethod: 'single',
  paidBy: [ALINE],
  yourTotal: 3000,
  version: 1,
}

const pix = { type: 'phone', masked: 'Celular · (11) •••••-4321', informedById: null, payload: PAYLOAD }

// Você deve R$ 30,00 à Aline, que tem chave (informada por você)
const YOU_OWE: Settlement = {
  ...(EMPTY_SETTLEMENT as Settlement),
  pending: 3000,
  debts: [{ from: YOU, to: ALINE, amount: 3000, merged: false, canMark: true, receiverHasPix: true, pix: { ...pix, informedById: YOU } }],
}

// O Diego te deve R$ 30,00
const OWED: Settlement = {
  ...(EMPTY_SETTLEMENT as Settlement),
  pending: 3000,
  debts: [{ from: DIEGO, to: YOU, amount: 3000, merged: false, canMark: true, receiverHasPix: true, pix }],
}

// A mesma dívida, com a chave de quem recebe trocada há 2 dias
function withChangedKey(settlement: Settlement): Settlement {
  const changedAt = new Date(Date.now() - 2 * 86_400_000).toISOString()
  return { ...settlement, debts: settlement.debts.map((debt) => ({ ...debt, pix: { ...debt.pix!, changedAt } })) }
}

function racha(settlement: Settlement, link: unknown = LINK) {
  return {
    'GET /api/me': { status: 200, body: LIA },
    [`GET ${GROUP}`]: { status: 200, body: BAR },
    [`GET ${GROUP}/history`]: { status: 200, body: BAR_HISTORY },
    [`GET ${GROUP}/expenses`]: { status: 200, body: [PIZZA] },
    [`GET ${GROUP}/settlement`]: { status: 200, body: settlement },
    [`GET ${GROUP}/tab`]: { status: 200, body: EMPTY_TAB },
    [`GET ${GROUP}/link`]: { status: 200, body: link },
  }
}

function start(path: string) {
  window.history.replaceState(null, '', path)
  return render(<App />)
}

beforeEach(() => {
  window.localStorage.clear()
  window.sessionStorage.clear()
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('pagar pelo Pix', () => {
  it('quem deve paga pela tela do Pix: o QR, o copia e cola, os passos e o aviso no zap', async () => {
    const user = userEvent.setup()
    const writeText = vi.fn(async () => undefined)
    vi.stubGlobal('navigator', { ...navigator, clipboard: { writeText } })
    mockApi(racha(YOU_OWE))
    start(`/rachas/${BAR.id}`)

    expect(await screen.findByRole('button', { name: 'Pagar R$ 30,00 pra Aline com Pix' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Pagar minha parte' }))

    expect(await screen.findByRole('heading', { name: 'R$ 30,00' })).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pix/${YOU}/${ALINE}`)
    expect(screen.getByText('Pra Aline, do Bar do Zé.')).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'QR code do Pix de R$ 30,00 pra Aline' })).toBeInTheDocument()
    expect(screen.getByText('Celular · (11) •••••-4321 · informada por Você')).toBeInTheDocument()
    expect(screen.getByText(PAYLOAD)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Copiar código' }))
    expect(writeText).toHaveBeenCalledWith(PAYLOAD)
    expect(screen.getByRole('button', { name: 'Código copiado!' })).toBeInTheDocument()
    expect(screen.getByText('Depois do pagamento, Aline marca como pago no app.')).toBeInTheDocument()
    const notice = screen.getByRole('link', { name: 'Avisar Aline no zap' })
    expect(notice).toHaveAttribute('href', `https://wa.me/?text=${encodeURIComponent('Oi, Aline! Paguei R$ 30,00 do Bar do Zé pelo Pix.')}`)
    expect(notice).toHaveAttribute('rel', 'noopener noreferrer')
  })

  it('quem recebe mostra o próprio Pix e cobra pelo zap, com o link de consulta', async () => {
    const user = userEvent.setup()
    mockApi(racha(OWED))
    start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Mostrar meu Pix pra Diego' }))

    expect(await screen.findByText('Diego te paga, do Bar do Zé.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Cobrar Diego no zap' })).toHaveAttribute(
      'href',
      `https://wa.me/?text=${encodeURIComponent(`Oi, Diego! Falta R$ 30,00 do Bar do Zé. Dá pra pagar pelo Pix aqui: ${LINK.url}`)}`,
    )
  })

  it('avisa quem vai pagar que a chave de quem recebe mudou há pouco tempo', async () => {
    mockApi(racha(withChangedKey(YOU_OWE)))
    start(`/rachas/${BAR.id}/pix/${YOU}/${ALINE}`)

    expect(await screen.findByRole('note')).toHaveTextContent(
      'A chave Pix de Aline mudou há 2 dias. Confira o nome de quem recebe no app do banco antes de pagar.',
    )
  })

  it('sem troca recente não há aviso, nem para quem mostra o próprio Pix', async () => {
    mockApi(racha(YOU_OWE))
    const { unmount } = start(`/rachas/${BAR.id}/pix/${YOU}/${ALINE}`)
    expect(await screen.findByRole('img', { name: /QR code do Pix/ })).toBeInTheDocument()
    expect(screen.queryByRole('note')).not.toBeInTheDocument()
    unmount()

    mockApi(racha(withChangedKey(OWED)))
    start(`/rachas/${BAR.id}/pix/${DIEGO}/${YOU}`)
    expect(await screen.findByRole('img', { name: /QR code do Pix/ })).toBeInTheDocument()
    expect(screen.queryByRole('note')).not.toBeInTheDocument()
  })

  it('sem a sua chave, a dívida oferece cadastrar; sem a chave de quem recebe, a linha avisa', async () => {
    const user = userEvent.setup()
    mockApi({ ...racha({ ...OWED, debts: [{ ...OWED.debts[0], pix: null, receiverHasPix: false }] }), 'GET /api/me/pix': { status: 204 } })
    const { unmount } = start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Cadastrar a minha chave Pix' }))
    expect(await screen.findByRole('heading', { name: 'Sua chave Pix' })).toBeInTheDocument()
    unmount()

    mockApi(racha({ ...YOU_OWE, debts: [{ ...YOU_OWE.debts[0], pix: null, receiverHasPix: false }] }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Aline ainda não cadastrou a chave Pix.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Pagar R\$/ })).not.toBeInTheDocument()
  })

  it('quem administra vê "Adicionar a chave Pix" para quem não tem conta e não tem chave', async () => {
    mockApi(racha({ ...OWED, debts: [{ from: DIEGO, to: ALINE, amount: 1500, merged: false, canMark: true, receiverHasPix: false, pix: null }] }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByRole('button', { name: 'Adicionar a chave Pix de Aline' })).toBeInTheDocument()
  })
})

describe('mandar no zap', () => {
  it('quem recebe manda o link de consulta no zap; com o link desligado, o botão trava', async () => {
    const user = userEvent.setup()
    const open = vi.spyOn(window, 'open').mockReturnValue(null)
    mockApi(racha(OWED))
    const { unmount } = start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Mandar no zap' }))
    expect(open).toHaveBeenCalledWith(
      `https://wa.me/?text=${encodeURIComponent(`A conta do Bar do Zé fechou no Racha. Veja quanto você deve e pague pelo Pix: ${LINK.url}`)}`,
      '_blank',
      'noopener,noreferrer',
    )
    expect(screen.getByRole('button', { name: 'Lançar outra conta' })).toBeInTheDocument()
    unmount()

    mockApi(racha(OWED, { ...LINK, enabled: false }))
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByRole('button', { name: 'Mandar no zap' })).toBeDisabled()
    expect(screen.getByText('O link de consulta está desligado. Dá pra ligar na engrenagem.')).toBeInTheDocument()
  })
})

describe('a sua chave Pix', () => {
  it('cadastra a chave, e ela aparece mascarada no perfil', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/me/pix': { status: 204 },
      'PUT /api/me/pix': { status: 200, body: { type: 'cpf', masked: 'CPF · •••.982.247-••', informedById: null } },
    })
    start('/perfil')
    await user.click(await screen.findByRole('button', { name: 'Cadastrar a sua chave Pix' }))

    // A aleatória vem marcada, por privacidade
    expect(await screen.findByRole('button', { name: 'Chave aleatória' })).toHaveAttribute('aria-pressed', 'true')
    await user.click(screen.getByRole('button', { name: 'CPF' }))
    await user.type(screen.getByLabelText('CPF'), '529.982.247-25')
    await user.click(screen.getByRole('button', { name: 'Salvar a chave' }))

    expect(await screen.findByText('CPF · •••.982.247-••')).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Chave Pix salva. Mandamos um aviso pro seu e-mail.')
    expect(api.calls.find((c) => c.method === 'PUT')!.body).toEqual({ type: 'cpf', value: '529.982.247-25' })
  })

  it('com o login antigo, pede para entrar de novo e volta com o que foi digitado', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/me/pix': { status: 204 },
      'PUT /api/me/pix': { status: 403, body: { error: 'Por segurança, entre de novo antes de trocar a chave Pix.', reauth: true } },
      'POST /api/auth/logout': { status: 204 },
      'GET /api/auth/providers': { status: 200, body: { google: false } },
    })
    const { unmount } = start('/perfil/pix')
    await user.type(await screen.findByLabelText('Chave aleatória'), '123e4567-e12b-12d1-a456-426655440000')
    await user.click(screen.getByRole('button', { name: 'Salvar a chave' }))
    expect(await screen.findByText('Por segurança, entre de novo antes de trocar a chave Pix.')).toBeInTheDocument()

    api.set('GET /api/me', { status: 401 })
    await user.click(screen.getByRole('button', { name: 'Entrar de novo' }))
    await waitFor(() => expect(window.location.pathname).toBe('/entrar'))
    expect(api.calls.some((c) => c.method === 'POST' && c.path === '/api/auth/logout')).toBe(true)
    unmount()

    // Depois do login, o app volta para a chave, já preenchida
    api.set('GET /api/me', { status: 200, body: LIA })
    api.set('GET /api/groups', { status: 200, body: [] })
    start('/')
    expect(await screen.findByLabelText('Chave aleatória')).toHaveValue('123e4567-e12b-12d1-a456-426655440000')
    expect(window.location.pathname).toBe('/perfil/pix')
    expect(window.sessionStorage.getItem('racha.pending-pix')).toBeNull()
  })

  it('depois de voltar do login e salvar, o formulário fecha, e trocar de novo começa em branco', async () => {
    const user = userEvent.setup()
    rememberPendingPix({ type: 'random', value: '123e4567-e12b-12d1-a456-426655440000' })
    mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/me/pix': { status: 204 },
      'PUT /api/me/pix': { status: 200, body: { type: 'random', masked: 'Aleatória · 123e••••', informedById: null } },
    })
    start('/perfil/pix')
    await user.click(await screen.findByRole('button', { name: 'Salvar a chave' }))

    expect(await screen.findByText('Aleatória · 123e••••')).toBeInTheDocument()
    expect(screen.queryByLabelText('Chave aleatória')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Trocar a chave' }))
    expect(screen.getByLabelText('Chave aleatória')).toHaveValue('')
  })

  it('entrando de novo com o código do e-mail, sem recarregar a página, também volta com o que foi digitado', async () => {
    const user = userEvent.setup()
    mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/me/pix': { status: 204 },
      'PUT /api/me/pix': { status: 403, body: { error: 'Por segurança, entre de novo antes de trocar a chave Pix.', reauth: true } },
      'GET /api/groups': { status: 200, body: [] },
      'GET /api/auth/providers': { status: 200, body: { google: false } },
      'POST /api/auth/logout': { status: 204 },
      'POST /api/auth/email/link': { status: 204 },
      'POST /api/auth/email/code': { status: 200, body: { user: LIA, created: false } },
    })
    start('/perfil/pix')
    await user.type(await screen.findByLabelText('Chave aleatória'), '123e4567-e12b-12d1-a456-426655440000')
    await user.click(screen.getByRole('button', { name: 'Salvar a chave' }))
    await user.click(await screen.findByRole('button', { name: 'Entrar de novo' }))
    await signInWithCode(user)

    expect(await screen.findByLabelText('Chave aleatória')).toHaveValue('123e4567-e12b-12d1-a456-426655440000')
    expect(window.location.pathname).toBe('/perfil/pix')
  })
})

describe('a chave de quem não tem conta', () => {
  it('quem administra informa a chave, só depois de confirmar que a pessoa autorizou', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...racha(OWED),
      [`GET ${GROUP}/members/${ALINE}/pix`]: { status: 204 },
      [`PUT ${GROUP}/members/${ALINE}/pix`]: { status: 200, body: { type: 'email', masked: 'E-mail · a•••@exemplo.com', informedById: YOU } },
    })
    start(`/rachas/${BAR.id}/pessoas/${ALINE}`)
    await user.click(await screen.findByRole('button', { name: 'Adicionar a chave Pix de Aline' }))

    await user.click(await screen.findByRole('button', { name: 'E-mail' }))
    await user.type(screen.getByLabelText('E-mail'), 'aline@exemplo.com')
    const save = screen.getByRole('button', { name: 'Salvar a chave' })
    expect(save).toBeDisabled()
    await user.click(screen.getByRole('checkbox', { name: 'Aline me passou esta chave pra receber' }))
    await user.click(save)

    await waitFor(() => expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pessoas/${ALINE}`))
    expect(api.calls.find((c) => c.method === 'PUT')!.body).toEqual({ type: 'email', value: 'aline@exemplo.com', authorized: true })
  })
})

describe('acessibilidade das telas do Pix', () => {
  it.each([
    ['pagar', `/rachas/${BAR.id}/pix/${YOU}/${ALINE}`, YOU_OWE],
    ['pagar com a chave trocada', `/rachas/${BAR.id}/pix/${YOU}/${ALINE}`, withChangedKey(YOU_OWE)],
    ['mostrar o meu Pix', `/rachas/${BAR.id}/pix/${DIEGO}/${YOU}`, OWED],
    ['a sua chave', '/perfil/pix', OWED],
    ['a chave de quem não tem conta', `/rachas/${BAR.id}/pessoas/${ALINE}/pix`, OWED],
  ])('%s não tem violações da WCAG 2.2 AA', async (_, path, settlement) => {
    mockApi({ ...racha(settlement), 'GET /api/me/pix': { status: 204 }, [`GET ${GROUP}/members/${ALINE}/pix`]: { status: 204 } })
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    expect(await axeViolations(container)).toEqual([])
  })
})
