import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '../App.tsx'
import type { DeletionPreview } from '../api/accounts.ts'
import { pendingDeletion, rememberPendingDeletion } from '../session/pendingDeletion.ts'
import { LIA, mockApi, SUMMARIES } from '../test/api-mock.ts'
import { axeViolations } from '../test/axe.ts'
import { signInWithCode } from '../test/sign-in.ts'

const SIGNED_IN = {
  'GET /api/me': { status: 200, body: LIA },
  'GET /api/groups': { status: 200, body: SUMMARIES },
  'GET /api/auth/providers': { status: 200, body: { google: false } },
}

// A Lia em três rachas: no Bar do Zé ela deve e tem a receber, e a Bia vira admin; o Churrasco
// só tinha ela com conta e nenhuma dívida; o Cinema também só tinha ela, mas ainda tem dívida
const PREVIEW: DeletionPreview = {
  recentLogin: true,
  hasPixKey: true,
  groups: [
    {
      id: '0193f0b2-0000-7000-8000-0000000000b1',
      name: 'Bar do Zé',
      fate: 'stays',
      newAdmin: 'Bia',
      youOwe: [{ name: 'Aline', amount: 3000 }],
      owedToYou: [{ name: 'Diego', amount: 2000 }],
    },
    { id: '0193f0b2-0000-7000-8000-0000000000b2', name: 'Churrasco', fate: 'deleted', newAdmin: null, youOwe: [], owedToYou: [] },
    { id: '0193f0b2-0000-7000-8000-0000000000b3', name: 'Cinema', fate: 'unattended', newAdmin: null, youOwe: [], owedToYou: [] },
  ],
}

function start(path: string) {
  window.history.replaceState(null, '', path)
  return render(<App />)
}

// O jsdom não baixa arquivos: guarda o nome de cada download que o app começou
function watchDownloads() {
  const names: string[] = []
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    names.push(this.download)
  })
  URL.createObjectURL = vi.fn(() => 'blob:racha-teste')
  URL.revokeObjectURL = vi.fn()
  return names
}

beforeEach(() => {
  window.localStorage.clear()
  window.sessionStorage.clear()
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('baixar os dados', () => {
  it('o perfil baixa o arquivo na hora, com o nome que a API dá', async () => {
    const user = userEvent.setup()
    const downloads = watchDownloads()
    mockApi({ ...SIGNED_IN })
    const fake = globalThis.fetch
    const headers: Headers[] = []
    vi.stubGlobal('fetch', async (input: RequestInfo | URL, init?: RequestInit) => {
      if (input !== '/api/me/export') return fake(input, init)
      headers.push(new Headers(init?.headers))
      return new Response('{"version":1}', {
        headers: {
          'Content-Type': 'application/json; charset=utf-8',
          'Content-Disposition': "attachment; filename=racha-dados-2026-12-22.json; filename*=UTF-8''racha-dados-2026-12-22.json",
        },
      })
    })
    start('/perfil')

    await user.click(await screen.findByRole('button', { name: 'Baixar os meus dados' }))

    await waitFor(() => expect(downloads).toEqual(['racha-dados-2026-12-22.json']))
    expect(headers[0].get('X-Racha')).toBe('1')
  })

  it('sem internet, avisa no próprio cartão', async () => {
    const user = userEvent.setup()
    const downloads = watchDownloads()
    mockApi({ ...SIGNED_IN, 'GET /api/me/export': 'offline' })
    start('/perfil')

    await user.click(await screen.findByRole('button', { name: 'Baixar os meus dados' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Não deu pra falar com o Racha')
    expect(downloads).toEqual([])
  })
})

describe('excluir a conta', () => {
  it('mostra o que muda em cada racha e exclui depois da confirmação', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      'GET /api/me/deletion': { status: 200, body: PREVIEW },
      'DELETE /api/me': { status: 204 },
    })
    start('/perfil')

    await user.click(await screen.findByRole('button', { name: 'Excluir a conta' }))

    expect(window.location.pathname).toBe('/perfil/excluir')
    expect(await screen.findByRole('heading', { name: 'Excluir a sua conta' })).toBeInTheDocument()
    const groups = within(screen.getByRole('list')).getAllByRole('listitem')
    expect(groups.map((g) => g.textContent)).toEqual([
      'Bar do ZéVocê deve R$ 30,00 pra Aline.Diego te deve R$ 20,00.Bia vira admin.',
      'ChurrascoO racha é apagado junto: só você tinha conta nele, e ninguém deve nada.',
      'CinemaO racha fica sem ninguém com conta. Ele continua no link de consulta, e quem entrar pelo convite vira admin.',
    ])
    expect(screen.getByText(/quem te deve não vê mais a sua chave Pix/)).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'DELETE')).toBe(false)

    await user.click(screen.getByRole('button', { name: 'Excluir a minha conta' }))
    expect(screen.getByText('Excluir a sua conta agora?')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sim, excluir' }))

    await waitFor(() => expect(window.location.pathname).toBe('/entrar'))
    expect(await screen.findByRole('status')).toHaveTextContent('Sua conta foi excluída. Mandamos um aviso pro seu e-mail.')
    const deletion = api.calls.find((c) => c.method === 'DELETE' && c.path === '/api/me')
    expect(deletion?.headers.get('X-Racha')).toBe('1')
  })

  it('cancelar a confirmação não exclui nada', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...SIGNED_IN, 'GET /api/me/deletion': { status: 200, body: { ...PREVIEW, groups: [] } } })
    start('/perfil/excluir')

    await user.click(await screen.findByRole('button', { name: 'Excluir a minha conta' }))
    await user.click(screen.getByRole('button', { name: 'Cancelar' }))

    expect(screen.getByRole('button', { name: 'Excluir a minha conta' })).toBeInTheDocument()
    expect(screen.queryByRole('list')).not.toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'DELETE')).toBe(false)
  })

  it('com o login antigo, pede para entrar de novo e volta para a tela depois', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      'GET /api/me/deletion': { status: 200, body: { ...PREVIEW, recentLogin: false } },
      'POST /api/auth/logout': { status: 204 },
    })
    start('/perfil/excluir')

    expect(await screen.findByRole('alert')).toHaveTextContent('Por segurança, entre de novo antes de excluir a conta.')
    expect(screen.queryByRole('button', { name: 'Excluir a minha conta' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Entrar de novo' }))

    await waitFor(() => expect(window.location.pathname).toBe('/entrar'))
    expect(api.calls.some((c) => c.method === 'POST' && c.path === '/api/auth/logout')).toBe(true)
    expect(pendingDeletion()).toBe(true)
  })

  it('depois do login novo, o app abre de volta na tela de excluir', async () => {
    rememberPendingDeletion()
    mockApi({ ...SIGNED_IN, 'GET /api/me/deletion': { status: 200, body: PREVIEW } })
    start('/')

    expect(await screen.findByRole('heading', { name: 'Excluir a sua conta' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/perfil/excluir')
    expect(pendingDeletion()).toBe(false)
  })

  it('entrando de novo com o código do e-mail, sem recarregar a página, também volta para a tela de excluir', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      'GET /api/me/deletion': { status: 200, body: { ...PREVIEW, recentLogin: false } },
      'POST /api/auth/logout': { status: 204 },
      'POST /api/auth/email/link': { status: 204 },
      'POST /api/auth/email/code': { status: 200, body: { user: LIA, created: false } },
    })
    start('/perfil/excluir')
    await user.click(await screen.findByRole('button', { name: 'Entrar de novo' }))
    api.set('GET /api/me/deletion', { status: 200, body: PREVIEW })
    await signInWithCode(user)

    expect(await screen.findByRole('button', { name: 'Excluir a minha conta' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/perfil/excluir')
  })

  it('se o login venceu enquanto a pessoa lia, a confirmação vira o pedido de entrar de novo', async () => {
    const user = userEvent.setup()
    mockApi({
      ...SIGNED_IN,
      'GET /api/me/deletion': { status: 200, body: PREVIEW },
      'DELETE /api/me': { status: 403, body: { error: 'Por segurança, entre de novo antes de excluir a conta.', reauth: true } },
    })
    start('/perfil/excluir')

    await user.click(await screen.findByRole('button', { name: 'Excluir a minha conta' }))
    await user.click(screen.getByRole('button', { name: 'Sim, excluir' }))

    expect(await screen.findByRole('button', { name: 'Entrar de novo' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/perfil/excluir')
  })

  it('a tela de excluir não tem violações da WCAG 2.2 AA', async () => {
    mockApi({ ...SIGNED_IN, 'GET /api/me/deletion': { status: 200, body: PREVIEW } })
    const { container } = start('/perfil/excluir')
    await screen.findByRole('heading', { name: 'Excluir a sua conta' })
    expect(await axeViolations(container)).toEqual([])
  })
})
