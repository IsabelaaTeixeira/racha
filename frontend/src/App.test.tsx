import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App.tsx'
import { watchInstall } from './pwa/install.ts'
import { LIA, mockApi } from './test/api-mock.ts'
import { axeViolations } from './test/axe.ts'

function start(path: string) {
  window.history.replaceState(null, '', path)
  return render(<App />)
}

const ANONYMOUS = { 'GET /api/me': { status: 401 }, 'GET /api/auth/providers': { status: 200, body: { google: false } } }

let stopInstallWatch = () => {}

beforeEach(() => {
  window.localStorage.clear()
  stopInstallWatch = watchInstall()
})

afterEach(() => {
  stopInstallWatch()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('entrar', () => {
  it('quem não entrou vai para a tela de entrar, com o e-mail como ação principal', async () => {
    mockApi({ ...ANONYMOUS })
    start('/perfil')
    expect(await screen.findByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/entrar')
    expect(screen.queryByRole('button', { name: 'Entrar com Google' })).not.toBeInTheDocument()
  })

  it('com o Google configurado, oferece os dois jeitos de entrar', async () => {
    mockApi({ ...ANONYMOUS, 'GET /api/auth/providers': { status: 200, body: { google: true } } })
    start('/entrar')
    expect(await screen.findByRole('button', { name: 'Entrar com Google' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
  })

  it('avisa quando o login com o Google não deu certo', async () => {
    mockApi({ ...ANONYMOUS })
    start('/entrar?erro=google')
    expect(await screen.findByRole('alert')).toHaveTextContent('Não deu pra entrar com o Google')
    expect(window.location.search).toBe('')
  })

  it('pede o link pelo e-mail, com o cabeçalho do site e o e-mail em minúsculas', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...ANONYMOUS, 'POST /api/auth/email/link': { status: 204 } })
    start('/entrar')
    await user.click(await screen.findByRole('button', { name: 'Receber link no e-mail' }))
    await user.type(screen.getByRole('textbox', { name: 'Qual é o seu e-mail?' }), '  Lia@Exemplo.com ')
    await user.click(screen.getByRole('button', { name: 'Mandar o link' }))

    expect(await screen.findByRole('heading', { name: 'Olha o seu e-mail' })).toBeInTheDocument()
    expect(screen.getByText('lia@exemplo.com')).toBeInTheDocument()
    const request = api.calls.find((c) => c.path === '/api/auth/email/link')!
    expect(request.body).toEqual({ email: 'lia@exemplo.com' })
    expect(request.headers.get('X-Racha')).toBe('1')
  })

  it('e-mail sem @ mostra o erro e não deixa mandar', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS })
    start('/entrar/email')
    const field = await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' })
    await user.type(field, 'lia')
    expect(screen.getByText(/precisa de um @ e de um domínio/)).toBeInTheDocument()
    expect(field).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByRole('button', { name: 'Mandar o link' })).toBeDisabled()
  })

  it('mostra a mensagem da API quando o pedido é recusado', async () => {
    const user = userEvent.setup()
    mockApi({
      ...ANONYMOUS,
      'POST /api/auth/email/link': { status: 429, body: { error: 'Você já pediu vários links. Espere uns minutos e tente de novo.' } },
    })
    start('/entrar/email')
    await user.type(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' }), 'lia@exemplo.com')
    await user.click(screen.getByRole('button', { name: 'Mandar o link' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Você já pediu vários links')
  })

  it('reenviar o link avisa que foi reenviado', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS, 'POST /api/auth/email/link': { status: 204 } })
    start('/entrar/email')
    await user.type(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' }), 'lia@exemplo.com')
    await user.click(screen.getByRole('button', { name: 'Mandar o link' }))
    await user.click(await screen.findByRole('button', { name: 'Não chegou? Reenviar' }))
    expect(await screen.findByRole('button', { name: 'Reenviado!' })).toBeInTheDocument()
  })
})

describe('o link do e-mail', () => {
  it('tira o token da barra de endereço, entra com um toque e pede o nome de quem é novo', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...ANONYMOUS,
      'POST /api/auth/email/verify': { status: 200, body: { user: { ...LIA, name: null }, created: true } },
      'PATCH /api/me': (body) => ({ status: 200, body: { ...LIA, name: (body as { name: string }).name } }),
    })
    start('/entrar/link#t=token-de-teste')

    await user.click(await screen.findByRole('button', { name: 'Entrar no Racha' }))
    expect(window.location.hash).toBe('')
    expect(api.calls.find((c) => c.path === '/api/auth/email/verify')!.body).toEqual({ token: 'token-de-teste' })

    await user.type(await screen.findByRole('textbox', { name: 'Como você quer aparecer nos rachas?' }), ' Lia ')
    await user.click(screen.getByRole('button', { name: 'Continuar' }))
    expect(await screen.findByRole('heading', { name: 'Oi, Lia!' })).toBeInTheDocument()
    expect(api.calls.find((c) => c.method === 'PATCH')!.body).toEqual({ name: 'Lia' })
  })

  it('link que não vale mais mostra o motivo e oferece pedir outro', async () => {
    const user = userEvent.setup()
    mockApi({
      ...ANONYMOUS,
      'POST /api/auth/email/verify': { status: 400, body: { error: 'Esse link não vale mais.' } },
    })
    start('/entrar/link#t=velho')
    await user.click(await screen.findByRole('button', { name: 'Entrar no Racha' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Esse link não vale mais.')
    await user.click(screen.getByRole('button', { name: 'Pedir outro link' }))
    expect(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' })).toBeInTheDocument()
  })
})

describe('conta', () => {
  it('quem entrou sem nome é levado a dizer o nome antes de tudo', async () => {
    mockApi({ 'GET /api/me': { status: 200, body: { ...LIA, name: null } } })
    start('/')
    expect(await screen.findByRole('textbox', { name: 'Como você quer aparecer nos rachas?' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/perfil/nome')
  })

  it('no perfil, a aparência muda o app inteiro e fica guardada no aparelho', async () => {
    const user = userEvent.setup()
    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/perfil')
    await user.click(await screen.findByRole('button', { name: 'Escuro' }))
    expect(screen.getByRole('button', { name: 'Escuro' })).toHaveAttribute('aria-pressed', 'true')
    expect(document.documentElement.dataset.theme).toBe('dark')
    expect(window.localStorage.getItem('racha.theme')).toBe('dark')
    expect(screen.getByText('Sempre escuro, mesmo com o celular no claro.')).toBeInTheDocument()
  })

  it('sair desconecta e volta para a tela de entrar', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...ANONYMOUS, 'GET /api/me': { status: 200, body: LIA }, 'POST /api/auth/logout': { status: 204 } })
    start('/perfil')
    await user.click(await screen.findByRole('button', { name: 'Sair' }))
    expect(await screen.findByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path === '/api/auth/logout')).toBe(true)
  })

  it('sair de todos os aparelhos pede confirmação antes', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...ANONYMOUS, 'GET /api/me': { status: 200, body: LIA }, 'POST /api/auth/logout-all': { status: 204 } })
    start('/perfil')
    await user.click(await screen.findByRole('button', { name: 'Sair de todos os aparelhos' }))
    expect(api.calls.some((c) => c.path === '/api/auth/logout-all')).toBe(false)
    await user.click(screen.getByRole('button', { name: 'Sair de todos' }))
    expect(await screen.findByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
    expect(api.calls.some((c) => c.path === '/api/auth/logout-all')).toBe(true)
  })

  it('com a API fora do ar, mostra o aviso e tenta de novo', async () => {
    const user = userEvent.setup()
    const api = mockApi({ 'GET /api/me': { status: 503 } })
    start('/')
    expect(await screen.findByRole('heading', { name: 'Não deu pra abrir o Racha' })).toBeInTheDocument()
    api.set('GET /api/me', { status: 200, body: LIA })
    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }))
    expect(await screen.findByRole('heading', { name: 'Oi, Lia!' })).toBeInTheDocument()
  })
})

describe('app instalável', () => {
  // O aviso que o Chrome dispara quando dá para instalar, com a função que abre a instalação
  function offerInstall() {
    const prompt = vi.fn(async () => {})
    const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), { prompt })
    window.dispatchEvent(event)
    return { event, prompt }
  }

  it('no perfil, "Instalar o app" abre a instalação do navegador quando ele oferece', async () => {
    const user = userEvent.setup()
    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/perfil')
    const { event, prompt } = offerInstall()
    await user.click(await screen.findByRole('button', { name: 'Instalar o app' }))
    expect(prompt).toHaveBeenCalledOnce()
    // A faixa do próprio Chrome não aparece: a instalação fica só no perfil
    expect(event.defaultPrevented).toBe(true)
    expect(window.location.pathname).toBe('/perfil')
  })

  it('sem a instalação do navegador, leva ao passo a passo do aparelho', async () => {
    const user = userEvent.setup()
    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/perfil')
    await user.click(await screen.findByRole('button', { name: 'Instalar o app' }))
    expect(await screen.findByRole('heading', { name: 'Instalar no computador' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/perfil/instalar')
  })

  it('depois de instalado, o perfil não oferece instalar de novo', async () => {
    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/perfil')
    expect(await screen.findByRole('button', { name: 'Instalar o app' })).toBeInTheDocument()
    act(() => {
      window.dispatchEvent(new Event('appinstalled'))
    })
    expect(screen.queryByRole('button', { name: 'Instalar o app' })).not.toBeInTheDocument()
  })

  it('aberto pelo ícone da tela inicial, o perfil não mostra o botão', async () => {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: query === '(display-mode: standalone)',
      addEventListener() {},
      removeEventListener() {},
    }))
    stopInstallWatch()
    stopInstallWatch = watchInstall()
    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/perfil')
    expect(await screen.findByRole('button', { name: 'Escuro' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Instalar o app' })).not.toBeInTheDocument()
  })

  it('sem internet, avisa e abre sozinho quando a conexão volta', async () => {
    const online = vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    const api = mockApi({ 'GET /api/me': 'offline' })
    start('/')
    expect(await screen.findByRole('heading', { name: 'Sem internet' })).toBeInTheDocument()

    api.set('GET /api/me', { status: 200, body: LIA })
    online.mockReturnValue(true)
    act(() => {
      window.dispatchEvent(new Event('online'))
    })
    expect(await screen.findByRole('heading', { name: 'Oi, Lia!' })).toBeInTheDocument()
  })
})

describe('acessibilidade das telas', () => {
  it.each([
    ['entrar', '/entrar', ANONYMOUS],
    ['e-mail', '/entrar/email', ANONYMOUS],
    ['link', '/entrar/link#t=x', ANONYMOUS],
    ['perfil', '/perfil', { 'GET /api/me': { status: 200, body: LIA } }],
    ['nome', '/perfil/nome', { 'GET /api/me': { status: 200, body: LIA } }],
    ['instalar', '/perfil/instalar', { 'GET /api/me': { status: 200, body: LIA } }],
    ['início', '/', { 'GET /api/me': { status: 200, body: LIA } }],
  ])('a tela %s não tem violações da WCAG 2.2 AA', async (_, path, routes) => {
    mockApi({ ...routes })
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    expect(await axeViolations(container)).toEqual([])
  })
})
