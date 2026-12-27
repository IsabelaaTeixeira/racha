import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App.tsx'
import { watchInstall } from './pwa/install.ts'
import { rememberPendingLogin } from './session/pendingLogin.ts'
import { BAR, BAR_HISTORY, EMPTY_SETTLEMENT, EMPTY_TAB, INVITE_PREVIEW, INVITE_TOKEN, LIA, mockApi, SUMMARIES } from './test/api-mock.ts'
import { rememberPendingInvite } from './session/pendingInvite.ts'
import { axeViolations } from './test/axe.ts'
import { signInWithCode } from './test/sign-in.ts'

function start(path: string) {
  window.history.replaceState(null, '', path)
  return render(<App />)
}

const HOME = 'E aí, quem vai rachar hoje?'
const LANDING = 'Divida a conta sem treta.'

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
    // A tela limpa o endereço num efeito, logo depois de mostrar o aviso: espera por ele
    await waitFor(() => expect(window.location.search).toBe(''))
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
    expect(await screen.findByRole('heading', { name: HOME })).toBeInTheDocument()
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
    // Sem escolha guardada, o app está no claro
    expect(await screen.findByRole('button', { name: 'Claro' })).toHaveAttribute('aria-pressed', 'true')
    await user.click(screen.getByRole('button', { name: 'Escuro' }))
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
    expect(await screen.findByRole('heading', { name: HOME })).toBeInTheDocument()
  })
})

describe('o código do e-mail', () => {
  // Chega na tela "Olha o seu e-mail" pedindo o link, como a pessoa faria
  async function requestLink(user: ReturnType<typeof userEvent.setup>) {
    start('/entrar/email')
    await user.type(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' }), 'lia@exemplo.com')
    await user.click(screen.getByRole('button', { name: 'Mandar o link' }))
    return screen.findByRole('textbox', { name: 'Ou digite o código' })
  }

  it('entra com o código digitado, mesmo com espaço', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...ANONYMOUS,
      'POST /api/auth/email/link': { status: 204 },
      'POST /api/auth/email/code': { status: 200, body: { user: LIA, created: false } },
    })
    const field = await requestLink(user)
    expect(window.localStorage.getItem('racha.pending-login')).toContain('lia@exemplo.com')

    await user.type(field, '123 456')
    await user.click(screen.getByRole('button', { name: 'Entrar' }))

    expect(await screen.findByRole('heading', { name: HOME })).toBeInTheDocument()
    expect(api.calls.find((c) => c.path === '/api/auth/email/code')!.body).toEqual({
      email: 'lia@exemplo.com',
      code: '123456',
    })
    expect(window.localStorage.getItem('racha.pending-login')).toBeNull()
  })

  it('o campo aceita só números, e Entrar só libera com os 6 dígitos', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS, 'POST /api/auth/email/link': { status: 204 } })
    const field = await requestLink(user)
    expect(field).toHaveAttribute('autocomplete', 'one-time-code')
    expect(field).toHaveAttribute('inputmode', 'numeric')

    await user.type(field, '12a34')
    expect(field).toHaveValue('1234')
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeDisabled()
    await user.type(field, '56')
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeEnabled()
  })

  it('código errado mostra a mensagem da API junto do campo', async () => {
    const user = userEvent.setup()
    mockApi({
      ...ANONYMOUS,
      'POST /api/auth/email/link': { status: 204 },
      'POST /api/auth/email/code': { status: 400, body: { error: 'Esse código não confere ou já venceu.' } },
    })
    const field = await requestLink(user)
    await user.type(field, '000000')
    await user.click(screen.getByRole('button', { name: 'Entrar' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Esse código não confere ou já venceu.')
    expect(field).toHaveAttribute('aria-invalid', 'true')
  })

  it('reaberto no meio do login, o app volta para o campo do código', async () => {
    rememberPendingLogin('lia@exemplo.com')
    mockApi({ ...ANONYMOUS })
    start('/')
    expect(await screen.findByRole('textbox', { name: 'Ou digite o código' })).toBeInTheDocument()
    expect(screen.getByText('lia@exemplo.com')).toBeInTheDocument()
    expect(window.location.pathname).toBe('/entrar/email/enviado')
  })

  it('um pedido vencido não é retomado', async () => {
    rememberPendingLogin('lia@exemplo.com', Date.now() - 16 * 60 * 1000)
    mockApi({ ...ANONYMOUS })
    start('/')
    expect(await screen.findByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/')
  })

  it('"Usar outro e-mail" esquece o pedido', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS, 'POST /api/auth/email/link': { status: 204 } })
    await requestLink(user)
    await user.click(screen.getByRole('button', { name: 'Usar outro e-mail' }))
    expect(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' })).toBeInTheDocument()
    expect(window.localStorage.getItem('racha.pending-login')).toBeNull()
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
    mockApi({ 'GET /api/me': { status: 200, body: LIA }, 'GET /api/me/pix': { status: 204 } })
    start('/perfil')
    expect(await screen.findByRole('button', { name: 'Instalar o app' })).toBeInTheDocument()
    // O cartão da chave Pix carrega depois: espera a tela assentar antes de instalar
    await screen.findByRole('button', { name: 'Cadastrar a sua chave Pix' })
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
    // A tela passa a escutar a volta da conexão num efeito, que pode rodar um instante depois
    // de o aviso aparecer: numa máquina lenta, um aviso único se perderia. Repetir o aviso até
    // o app abrir é como a conexão oscilando antes de firmar.
    await waitFor(() => {
      window.dispatchEvent(new Event('online'))
      expect(screen.getByRole('heading', { name: HOME })).toBeInTheDocument()
    })
  })
})

// Com a Lia conectada e o racha Bar do Zé
const SIGNED_IN = {
  'GET /api/me': { status: 200, body: LIA },
  [`GET /api/groups/${BAR.id}`]: { status: 200, body: BAR },
  [`GET /api/groups/${BAR.id}/history`]: { status: 200, body: BAR_HISTORY },
  [`GET /api/groups/${BAR.id}/invite`]: { status: 200, body: { url: `http://localhost:3000/c/${INVITE_TOKEN}` } },
  [`GET /api/groups/${BAR.id}/expenses`]: { status: 200, body: [] },
  [`GET /api/groups/${BAR.id}/settlement`]: { status: 200, body: EMPTY_SETTLEMENT },
  [`GET /api/groups/${BAR.id}/tab`]: { status: 200, body: EMPTY_TAB },
}

describe('rachas', () => {
  it('o início lista os rachas abertos e abre cada um', async () => {
    const user = userEvent.setup()
    mockApi({ ...SIGNED_IN, 'GET /api/groups': { status: 200, body: SUMMARIES } })
    start('/')
    expect(await screen.findByRole('heading', { name: HOME })).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: /Viagem de fim de ano/ })).toHaveTextContent('3 pessoas · 0 despesas')
    await user.click(screen.getByRole('button', { name: /Bar do Zé/ }))
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}`)
  })

  it('sem rachas, o início convida a começar um', async () => {
    mockApi({ 'GET /api/me': { status: 200, body: LIA }, 'GET /api/groups': { status: 200, body: [] } })
    start('/')
    expect(await screen.findByText('Nenhum racha aberto.')).toBeInTheDocument()
    expect(screen.getByText('Bora começar um?')).toBeInTheDocument()
  })

  it('cria um racha rápido em dois passos: o nome e quem tá na mesa', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      'GET /api/groups': { status: 200, body: [] },
      'POST /api/groups': { status: 201, body: BAR },
    })
    start('/')
    await user.click(await screen.findByRole('button', { name: /Racha rápido/ }))
    expect(screen.getByText('PASSO 1 DE 2')).toBeInTheDocument()
    const continuar = screen.getByRole('button', { name: 'Continuar' })
    expect(continuar).toBeDisabled()
    await user.type(screen.getByRole('textbox', { name: 'Onde é o rolê?' }), '  Bar do Zé ')
    await user.click(continuar)

    expect(await screen.findByRole('heading', { name: 'Quem tá na mesa?' })).toHaveFocus()
    const criar = screen.getByRole('button', { name: 'Criar racha' })
    expect(criar).toBeDisabled()
    const field = screen.getByRole('textbox', { name: 'Nome de quem vai entrar no racha' })
    await user.type(field, 'Aline{Enter}')
    await user.type(field, 'Bruno')
    await user.click(screen.getByRole('button', { name: 'Adicionar' }))
    await user.click(screen.getByRole('button', { name: 'Tirar Bruno do racha' }))
    await user.type(field, ' aline {Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('aline já está na lista.')
    await user.clear(field)
    await user.type(field, 'lia{Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('lia é o seu nome no racha.')

    await user.click(criar)
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
    expect(api.calls.find((c) => c.method === 'POST' && c.path === '/api/groups')!.body).toEqual({
      name: 'Bar do Zé',
      kind: 'quick',
      people: ['Aline'],
    })
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}`)
  })

  it('o racha fixo pergunta do jeito dele e volta ao passo anterior sem perder o nome', async () => {
    const user = userEvent.setup()
    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/novo/fixo')
    await user.type(await screen.findByRole('textbox', { name: 'Qual é o racha?' }), 'Viagem')
    await user.click(screen.getByRole('button', { name: 'Continuar' }))
    expect(await screen.findByRole('heading', { name: 'Quem tá no racha?' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Voltar' }))
    expect(screen.getByRole('textbox', { name: 'Qual é o racha?' })).toHaveValue('Viagem')
  })

  it('as abas trocam pelo teclado e o endereço acompanha', async () => {
    const user = userEvent.setup()
    mockApi({ ...SIGNED_IN })
    start(`/rachas/${BAR.id}`)
    expect(await screen.findByText('Nenhuma conta ainda.')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Pessoas' }))
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pessoas`)
    await user.keyboard('{ArrowRight}')
    expect(screen.getByRole('tab', { name: 'Histórico' })).toHaveFocus()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/historico`)
    expect(await screen.findByText('Você criou o racha.')).toBeInTheDocument()
    expect(screen.getByText('Você corrigiu o nome de Dieog para Diego.')).toBeInTheDocument()
  })

  it('na aba Pessoas, mostra quem tem conta, acrescenta alguém e cada pessoa abre a tela dela', async () => {
    const user = userEvent.setup()
    const carla = { id: '0193f0b2-0000-7000-8000-00000000a004', name: 'Carla', hasAccount: false, isAdmin: false }
    const api = mockApi({
      ...SIGNED_IN,
      [`POST /api/groups/${BAR.id}/members`]: { status: 201, body: carla },
      [`PATCH /api/groups/${BAR.id}/members/0193f0b2-0000-7000-8000-00000000a002`]: { status: 200, body: { ...BAR.members[1], name: 'Aline Paula' } },
    })
    start(`/rachas/${BAR.id}/pessoas`)

    const lia = await screen.findByRole('button', { name: /^Lia/ })
    expect(lia).toHaveTextContent('admin')
    expect(lia).toHaveTextContent('você')
    expect(screen.getByRole('button', { name: /^Aline/ })).toHaveTextContent('sem conta')

    await user.type(screen.getByRole('textbox', { name: 'Chegou mais alguém?' }), 'Carla{Enter}')
    expect(await screen.findByRole('button', { name: /^Carla/ })).toBeInTheDocument()
    expect(api.calls.find((c) => c.method === 'POST')!.body).toEqual({ name: 'Carla' })
    await user.type(screen.getByRole('textbox', { name: 'Chegou mais alguém?' }), 'diego{Enter}')
    expect(screen.getByRole('alert')).toHaveTextContent('Já tem diego no racha.')

    // Corrigir o nome mora na tela da pessoa
    await user.click(screen.getByRole('button', { name: /^Aline/ }))
    expect(await screen.findByRole('heading', { name: 'Aline', level: 1 })).toBeInTheDocument()
    expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a002`)
    const field = screen.getByRole('textbox', { name: 'Nome no racha' })
    await user.clear(field)
    await user.type(field, 'Aline Paula')
    await user.click(screen.getByRole('button', { name: 'Salvar' }))
    expect(await screen.findByRole('heading', { name: 'Aline Paula', level: 1 })).toBeInTheDocument()
    expect(screen.getByText('Nome salvo.')).toBeInTheDocument()
    expect(api.calls.find((c) => c.method === 'PATCH')!.body).toEqual({ name: 'Aline Paula' })
  })

  it('um racha que não existe (ou de outra pessoa) mostra o aviso e volta ao início', async () => {
    const user = userEvent.setup()
    const missing = '0193f0b2-0000-7000-8000-00000000dead'
    mockApi({
      'GET /api/me': { status: 200, body: LIA },
      'GET /api/groups': { status: 200, body: [] },
      [`GET /api/groups/${missing}`]: { status: 404, body: { error: 'Esse racha não existe ou você não está nele.' } },
    })
    start(`/rachas/${missing}`)
    expect(await screen.findByRole('heading', { name: 'Não deu pra abrir o racha' })).toBeInTheDocument()
    expect(screen.getByText('Esse racha não existe ou você não está nele.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Voltar ao início' }))
    // O título da tela é a pergunta, e é para ele que o foco vai (o "Racha" do topo é a marca)
    const home = await screen.findByRole('heading', { name: HOME, level: 1 })
    await waitFor(() => expect(home).toHaveFocus())
  })
})

describe('convite', () => {
  const INVITE = { [`GET /api/invites/${INVITE_TOKEN}`]: { status: 200, body: INVITE_PREVIEW } }

  it('na aba Pessoas, qualquer um copia o link, e o admin gera um novo', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      [`POST /api/groups/${BAR.id}/invite`]: { status: 200, body: { url: 'http://localhost:3000/c/link-novo-do-bar-do-z' } },
    })
    start(`/rachas/${BAR.id}/pessoas`)
    expect(await screen.findByText(`localhost:3000/c/${INVITE_TOKEN}`)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Copiar link' }))
    expect(await navigator.clipboard.readText()).toBe(`http://localhost:3000/c/${INVITE_TOKEN}`)
    expect(screen.getByRole('button', { name: 'Link copiado!' })).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Gerar link novo' }))
    expect(await screen.findByRole('status')).toHaveTextContent('Link novo gerado. O antigo parou de funcionar.')
    expect(screen.getByText('localhost:3000/c/link-novo-do-bar-do-z')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path === `/api/groups/${BAR.id}/invite`)).toBe(true)
  })

  it('quem não é admin não vê "Gerar link novo"', async () => {
    mockApi({
      ...SIGNED_IN,
      [`GET /api/groups/${BAR.id}`]: { status: 200, body: { ...BAR, you: '0193f0b2-0000-7000-8000-00000000a002', members: BAR.members.map((m) => (m.id === '0193f0b2-0000-7000-8000-00000000a002' ? { ...m, hasAccount: true } : m)) } },
    })
    start(`/rachas/${BAR.id}/pessoas`)
    expect(await screen.findByRole('button', { name: 'Copiar link' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Gerar link novo' })).not.toBeInTheDocument()
  })

  it('sem conta conectada, escolhe o nome, entra pelo e-mail e volta para o convite com a escolha marcada', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS, ...INVITE })
    start(`/c/${INVITE_TOKEN}`)
    expect(await screen.findByRole('heading', { name: 'Te chamaram pro racha Bar do Zé' })).toBeInTheDocument()
    const email = await screen.findByRole('button', { name: 'Receber link no e-mail' })
    expect(email).toBeDisabled()
    await user.click(screen.getByRole('radio', { name: 'Aline' }))
    await user.click(email)
    expect(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' })).toBeInTheDocument()
    expect(JSON.parse(window.localStorage.getItem('racha.pending-invite')!)).toMatchObject({
      token: INVITE_TOKEN,
      choice: { memberId: '0193f0b2-0000-7000-8000-00000000a002' },
    })
  })

  it('depois do login, volta ao convite com a escolha marcada e entra no racha', async () => {
    const user = userEvent.setup()
    rememberPendingInvite(INVITE_TOKEN, { memberId: '0193f0b2-0000-7000-8000-00000000a002' })
    const api = mockApi({
      ...SIGNED_IN,
      ...INVITE,
      'GET /api/groups': { status: 200, body: [] },
      [`POST /api/invites/${INVITE_TOKEN}/join`]: { status: 200, body: { groupId: BAR.id } },
    })
    start('/')
    expect(await screen.findByRole('radio', { name: 'Aline' })).toBeChecked()
    expect(window.location.pathname).toBe(`/c/${INVITE_TOKEN}`)
    // O convite guardado é apagado num efeito da tela, logo depois de ela aparecer
    await waitFor(() => expect(window.localStorage.getItem('racha.pending-invite')).toBeNull())

    await user.click(screen.getByRole('button', { name: 'Entrar no racha' }))
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
    expect(api.calls.find((c) => c.path.endsWith('/join'))!.body).toEqual({ memberId: '0193f0b2-0000-7000-8000-00000000a002' })
  })

  it.each([
    ['quem já tem conta', { user: LIA, created: false }],
    ['quem é novo', { user: { ...LIA, name: null }, created: true }],
  ])('%s entra com o código do e-mail, sem recarregar a página, e volta ao convite', async (_, login) => {
    const user = userEvent.setup()
    mockApi({
      ...ANONYMOUS,
      ...INVITE,
      'GET /api/groups': { status: 200, body: [] },
      'POST /api/auth/email/link': { status: 204 },
      'POST /api/auth/email/code': { status: 200, body: login },
    })
    start(`/c/${INVITE_TOKEN}`)
    await user.click(await screen.findByRole('radio', { name: 'Aline' }))
    await signInWithCode(user)

    expect(await screen.findByRole('button', { name: 'Entrar no racha' })).toBeEnabled()
    expect(screen.getByRole('radio', { name: 'Aline' })).toBeChecked()
    expect(window.location.pathname).toBe(`/c/${INVITE_TOKEN}`)
  })

  it('"Não estou na lista" entra com o nome digitado, que já vem com o do perfil', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      ...INVITE,
      [`POST /api/invites/${INVITE_TOKEN}/join`]: { status: 200, body: { groupId: BAR.id } },
    })
    start(`/c/${INVITE_TOKEN}`)
    await user.click(await screen.findByRole('radio', { name: 'Não estou na lista' }))
    expect(screen.getByRole('textbox', { name: 'Seu nome' })).toHaveValue('Lia')
    await user.click(screen.getByRole('button', { name: 'Entrar no racha' }))
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
    expect(api.calls.find((c) => c.path.endsWith('/join'))!.body).toEqual({ name: 'Lia' })
  })

  it('quem já está no racha vai direto para ele', async () => {
    const user = userEvent.setup()
    mockApi({ ...SIGNED_IN, [`GET /api/invites/${INVITE_TOKEN}`]: { status: 200, body: { ...INVITE_PREVIEW, groupId: BAR.id } } })
    start(`/c/${INVITE_TOKEN}`)
    expect(await screen.findByRole('heading', { name: 'Você já está nesse racha' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Abrir o racha' }))
    expect(await screen.findByRole('heading', { name: 'Bar do Zé' })).toBeInTheDocument()
  })

  it('um convite que não vale mais explica e leva ao início', async () => {
    mockApi({
      ...ANONYMOUS,
      [`GET /api/invites/${INVITE_TOKEN}`]: { status: 404, body: { error: "Esse convite não vale mais. Peça o link novo pra quem está no racha." } },
    })
    start(`/c/${INVITE_TOKEN}`)
    expect(await screen.findByRole('heading', { name: 'Esse convite não vale mais' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Ir para o início' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Tentar de novo' })).not.toBeInTheDocument()
  })

  it.each([
    ['sem internet', 'offline' as const, 'Não deu pra falar com o Racha. Confere a internet e tente de novo.'],
    ['com muitas tentativas', { status: 429, body: { error: 'Muitas tentativas seguidas.' } }, 'Muitas tentativas seguidas.'],
  ])('%s, o convite não é dado como vencido, e dá pra tentar de novo', async (_, failure, message) => {
    const user = userEvent.setup()
    const api = mockApi({ ...ANONYMOUS, [`GET /api/invites/${INVITE_TOKEN}`]: failure })
    start(`/c/${INVITE_TOKEN}`)
    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Não deu pra abrir o convite' })).toBeInTheDocument()

    api.set(`GET /api/invites/${INVITE_TOKEN}`, { status: 200, body: INVITE_PREVIEW })
    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }))
    expect(await screen.findByRole('heading', { name: 'Te chamaram pro racha Bar do Zé' })).toBeInTheDocument()
  })
})

describe('admins e saída', () => {
  // O Bar do Zé com a Bia, que entrou pelo convite e tem conta
  const BIA = { id: '0193f0b2-0000-7000-8000-00000000a005', name: 'Bia', hasAccount: true, isAdmin: false }
  const WITH_BIA = { ...BAR, members: [...BAR.members, BIA] }
  const group = (body: unknown) => ({ [`GET /api/groups/${BAR.id}`]: { status: 200, body } })

  it('o admin torna admin outra pessoa com conta', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...SIGNED_IN, ...group(WITH_BIA), [`POST /api/groups/${BAR.id}/members/0193f0b2-0000-7000-8000-00000000a005/admin`]: { status: 204 } })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a005`)
    await user.click(await screen.findByRole('button', { name: 'Tornar admin' }))
    expect(await screen.findByText('Bia agora é admin.')).toBeInTheDocument()
    expect(screen.getByText('admin')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'POST' && c.path.endsWith('/0193f0b2-0000-7000-8000-00000000a005/admin'))).toBe(true)
    // Já admin: um admin não tira outro
    expect(screen.getByText(/Um admin não tira outro/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Tirar do racha' })).not.toBeInTheDocument()
  })

  it('tirar do racha pede confirmação e volta para a lista', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...SIGNED_IN, [`DELETE /api/groups/${BAR.id}/members/0193f0b2-0000-7000-8000-00000000a002`]: { status: 204 } })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a002`)
    expect(await screen.findByRole('heading', { name: 'Aline', level: 1 })).toBeInTheDocument()
    // Sem conta: não dá para ser admin
    expect(screen.queryByRole('button', { name: 'Tornar admin' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Tirar do racha' }))
    expect(screen.getByText('O nome sai da lista do racha.')).toBeInTheDocument()
    expect(api.calls.some((c) => c.method === 'DELETE')).toBe(false)
    await user.click(screen.getByRole('button', { name: 'Sim, tirar' }))
    await waitFor(() => expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pessoas`))
    expect(api.calls.some((c) => c.method === 'DELETE' && c.path.endsWith('/members/0193f0b2-0000-7000-8000-00000000a002'))).toBe(true)
  })

  it('tirar quem tem conta explica que o nome fica e dá pra voltar pelo convite', async () => {
    const user = userEvent.setup()
    mockApi({ ...SIGNED_IN, ...group(WITH_BIA) })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a005`)
    await user.click(await screen.findByRole('button', { name: 'Tirar do racha' }))
    expect(screen.getByText(/Bia perde o acesso ao racha. O nome continua aqui, sem conta/)).toBeInTheDocument()
  })

  it('ao tirar quem tem conta, o app pergunta se troca os links que a pessoa conhece', async () => {
    const user = userEvent.setup()
    const member = `/api/groups/${BAR.id}/members/${BIA.id}`
    const removal = (api: ReturnType<typeof mockApi>) => api.calls.find((c) => c.method === 'DELETE')?.path

    // Sem marcar, os links continuam os mesmos
    const keep = mockApi({ ...SIGNED_IN, ...group(WITH_BIA), [`DELETE ${member}`]: { status: 204 } })
    start(`/rachas/${BAR.id}/pessoas/${BIA.id}`)
    await user.click(await screen.findByRole('button', { name: 'Tirar do racha' }))
    expect(screen.getByRole('checkbox', { name: 'Trocar o convite e o link de consulta' })).not.toBeChecked()
    await user.click(screen.getByRole('button', { name: 'Sim, tirar' }))
    await waitFor(() => expect(removal(keep)).toBe(member))
    cleanup()

    const replace = mockApi({ ...SIGNED_IN, ...group(WITH_BIA), [`DELETE ${member}?replaceLinks=true`]: { status: 204 } })
    start(`/rachas/${BAR.id}/pessoas/${BIA.id}`)
    await user.click(await screen.findByRole('button', { name: 'Tirar do racha' }))
    await user.click(screen.getByRole('checkbox', { name: 'Trocar o convite e o link de consulta' }))
    expect(screen.getByText(/Mande os novos pra quem não tem conta/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sim, tirar' }))
    await waitFor(() => expect(removal(replace)).toBe(`${member}?replaceLinks=true`))
    await waitFor(() => expect(window.location.pathname).toBe(`/rachas/${BAR.id}/pessoas`))
  })

  it('ao tirar um nome sem conta, não pergunta dos links: ninguém entrou com ele', async () => {
    const user = userEvent.setup()
    mockApi({ ...SIGNED_IN })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a002`)
    await user.click(await screen.findByRole('button', { name: 'Tirar do racha' }))
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
  })

  it('quem não é admin só corrige nomes sem conta', async () => {
    mockApi({ ...SIGNED_IN, ...group({ ...WITH_BIA, you: '0193f0b2-0000-7000-8000-00000000a005' }) })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a003`)
    expect(await screen.findByRole('textbox', { name: 'Nome no racha' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Tirar do racha' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Tornar admin' })).not.toBeInTheDocument()
  })

  it('o único admin não deixa a função; com outro admin, deixa com confirmação', async () => {
    const user = userEvent.setup()
    mockApi({ ...SIGNED_IN })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a001`)
    expect(await screen.findByText(/Só você é admin/)).toBeInTheDocument()
    cleanup()

    const api = mockApi({
      ...SIGNED_IN,
      ...group({ ...WITH_BIA, members: [...BAR.members, { ...BIA, isAdmin: true }] }),
      [`DELETE /api/groups/${BAR.id}/members/0193f0b2-0000-7000-8000-00000000a001/admin`]: { status: 204 },
    })
    start(`/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a001`)
    await user.click(await screen.findByRole('button', { name: 'Deixar de ser admin' }))
    await user.click(screen.getByRole('button', { name: 'Sim, deixar' }))
    await waitFor(() => expect(screen.queryByText('admin')).not.toBeInTheDocument())
    expect(api.calls.some((c) => c.method === 'DELETE' && c.path.endsWith('/0193f0b2-0000-7000-8000-00000000a001/admin'))).toBe(true)
  })

  it('sair do racha pela engrenagem pede confirmação e avisa no início', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      'GET /api/groups': { status: 200, body: [] },
      [`POST /api/groups/${BAR.id}/leave`]: { status: 204 },
    })
    start(`/rachas/${BAR.id}`)
    await user.click(await screen.findByRole('button', { name: 'Configurações do racha' }))
    expect(await screen.findByRole('heading', { name: 'Configurações' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sair do racha' }))
    expect(screen.getByText('Você deixa de ver o racha, e o seu saldo continua lá, no seu nome.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sim, sair' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Você saiu de Bar do Zé. O seu saldo continua lá, no seu nome.')
    expect(window.location.pathname).toBe('/')
    expect(api.calls.some((c) => c.method === 'POST' && c.path.endsWith('/leave'))).toBe(true)
    await user.click(screen.getByRole('button', { name: 'Ok' }))
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('só admin apaga o racha, com confirmação', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...SIGNED_IN,
      'GET /api/groups': { status: 200, body: [] },
      [`DELETE /api/groups/${BAR.id}`]: { status: 204 },
    })
    start(`/rachas/${BAR.id}/configuracoes`)
    await user.click(await screen.findByRole('button', { name: 'Apagar o racha' }))
    expect(screen.getByText('Apagar o racha Bar do Zé para todo mundo?')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sim, apagar' }))
    expect(await screen.findByRole('status')).toHaveTextContent('O racha Bar do Zé foi apagado.')
    expect(api.calls.some((c) => c.method === 'DELETE' && c.path === `/api/groups/${BAR.id}`)).toBe(true)
    cleanup()

    mockApi({ ...SIGNED_IN, ...group({ ...WITH_BIA, you: '0193f0b2-0000-7000-8000-00000000a005' }) })
    start(`/rachas/${BAR.id}/configuracoes`)
    expect(await screen.findByRole('button', { name: 'Sair do racha' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Apagar o racha' })).not.toBeInTheDocument()
  })
})

// O app instalado: o navegador responde que a tela está em display-mode standalone
function asInstalledApp() {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: query === '(display-mode: standalone)',
    media: query,
    addEventListener() {},
    removeEventListener() {},
  }))
}

describe('página inicial, privacidade e termos', () => {
  it('quem abre o site no navegador sem ter entrado vê a página inicial, com os botões de entrar', async () => {
    mockApi({ ...ANONYMOUS })
    start('/')
    expect(await screen.findByRole('heading', { level: 1, name: LANDING })).toBeInTheDocument()
    expect(screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent)).toEqual([
      'Sexta, bar, três pessoas.',
      'Cada um paga o seu.',
      'O Pix já sai com o valor.',
      'Seus amigos não precisam de conta.',
      'Racha pra tudo.',
      'Bora rachar?',
    ])
    expect(screen.getByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
    expect(screen.getByText(/você confirma que tem 18 anos ou mais/)).toHaveTextContent(
      'Primeira vez? Entrar já cria a sua conta. Ao entrar, você confirma que tem 18 anos ou mais, concorda com os termos de uso e leu a política de privacidade.',
    )
    expect(screen.getByRole('link', { name: 'termos de uso' })).toHaveAttribute('href', '/termos')
    expect(screen.getByRole('link', { name: 'política de privacidade' })).toHaveAttribute('href', '/privacidade')
    const footer = screen.getByRole('navigation', { name: 'Rodapé' })
    expect(within(footer).getByRole('link', { name: 'contato@racha.dev' })).toHaveAttribute('href', 'mailto:contato@racha.dev')
    expect(window.location.pathname).toBe('/')
  })

  it.each(['Entrar', 'Começar de graça'])('na página inicial, "%s" leva à tela de entrar, sem rolar até o fim', async (name) => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS })
    start('/')
    await user.click(await screen.findByRole('link', { name }))
    expect(window.location.pathname).toBe('/entrar')
    expect(screen.queryByRole('heading', { name: LANDING })).not.toBeInTheDocument()
  })

  it('o cartão da página inicial acompanha a cena que está na tela', async () => {
    mockApi({ ...ANONYMOUS })
    // Cada cena tem a altura da janela e começa uma janela abaixo do topo
    let scrolled = 0
    vi.spyOn(Element.prototype, 'getBoundingClientRect').mockImplementation(function (this: Element) {
      const index = [...document.querySelectorAll('[data-scene-text]')].indexOf(this)
      return { top: (index + 1) * window.innerHeight - scrolled } as DOMRect
    })
    const { container } = start('/')
    await screen.findByRole('heading', { name: LANDING })
    const story = container.querySelector('[data-scene]')
    expect(story).toHaveAttribute('data-scene', '1')
    scrolled = 2.1 * window.innerHeight
    act(() => void window.dispatchEvent(new Event('scroll')))
    expect(story).toHaveAttribute('data-scene', '2')
  })

  it('dá para parar os movimentos da página inicial e voltar', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS })
    const { container } = start('/')
    await user.click(await screen.findByRole('button', { name: 'Parar os movimentos' }))
    expect(container.querySelector('[data-paused]')).not.toBeNull()
    await user.click(screen.getByRole('button', { name: 'Voltar os movimentos' }))
    expect(container.querySelector('[data-paused]')).toBeNull()
  })

  it('com o Google configurado, a página inicial oferece os dois jeitos de entrar', async () => {
    mockApi({ ...ANONYMOUS, 'GET /api/auth/providers': { status: 200, body: { google: true } } })
    start('/')
    expect(await screen.findByRole('button', { name: 'Entrar com Google' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
  })

  it('o voltar do e-mail, no navegador, leva de volta à página inicial', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS })
    start('/')
    await user.click(await screen.findByRole('button', { name: 'Receber link no e-mail' }))
    expect(await screen.findByRole('textbox', { name: 'Qual é o seu e-mail?' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Voltar' }))
    expect(await screen.findByRole('heading', { name: LANDING })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/')
  })

  it('o app instalado abre direto na tela de entrar, sem a página inicial', async () => {
    asInstalledApp()
    mockApi({ ...ANONYMOUS })
    start('/')
    expect(await screen.findByRole('button', { name: 'Receber link no e-mail' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/entrar')
    expect(screen.queryByRole('heading', { name: LANDING })).not.toBeInTheDocument()
  })

  it('a tela de entrar também mostra a frase, com os links', async () => {
    mockApi({ ...ANONYMOUS })
    start('/entrar')
    expect(await screen.findByText(/você confirma que tem 18 anos ou mais/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'termos de uso' })).toHaveAttribute('href', '/termos')
  })

  it('o link da frase abre a privacidade sem recarregar, com a data, o responsável e o resumo', async () => {
    const user = userEvent.setup()
    mockApi({ ...ANONYMOUS })
    start('/')
    await user.click(await screen.findByRole('link', { name: 'política de privacidade' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Privacidade' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/privacidade')
    expect(document.title).toBe('Privacidade · Racha')
    expect(screen.getByText('Atualizada em', { exact: false })).toHaveTextContent('Atualizada em 26 de dezembro de 2026')
    expect(screen.getByText(/O Racha é mantido por Isabela T\., pessoa física/)).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Em resumo' })).toBeInTheDocument()
    const index = screen.getByRole('navigation', { name: 'Nesta página' })
    expect(within(index).getByRole('link', { name: 'Cookies e o que fica no seu aparelho' })).toHaveAttribute(
      'href',
      '#cookies',
    )
    expect(screen.getByRole('link', { name: 'Entrar' })).toHaveAttribute('href', '/entrar')
  })

  it('quem entrou e ainda não disse o nome pode ler os termos, e volta para os rachas', async () => {
    mockApi({ 'GET /api/me': { status: 200, body: { ...LIA, name: null } } })
    start('/termos')
    expect(await screen.findByRole('link', { name: 'Seus rachas' })).toHaveAttribute('href', '/')
    expect(screen.getByRole('heading', { level: 1, name: 'Termos de uso' })).toBeInTheDocument()
    expect(screen.getByText('Atualizados em', { exact: false })).toHaveTextContent('Atualizados em 23 de dezembro de 2026')
    expect(screen.getByRole('heading', { name: 'O Racha não movimenta dinheiro' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/termos')
  })

  it('com a API fora do ar, a privacidade abre do mesmo jeito', async () => {
    mockApi({ 'GET /api/me': { status: 503 } })
    start('/privacidade')
    expect(await screen.findByRole('heading', { level: 1, name: 'Privacidade' })).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('link', { name: 'Entrar' })).toBeInTheDocument())
    expect(screen.queryByText(/fora do ar/i)).not.toBeInTheDocument()
  })

  it('o primeiro nome mostra a frase; mudar o nome depois, não', async () => {
    mockApi({ 'GET /api/me': { status: 200, body: { ...LIA, name: null } } })
    start('/perfil/nome')
    expect(await screen.findByText(/Ao continuar, você confirma que tem 18 anos ou mais/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'política de privacidade' })).toHaveAttribute('href', '/privacidade')
    // É a última tela da entrada, na mesma moldura; mudar o nome depois já é uma tela do perfil
    expect(document.querySelector('.entry')).not.toBeNull()
    cleanup()

    mockApi({ 'GET /api/me': { status: 200, body: LIA } })
    start('/perfil/nome')
    expect(await screen.findByRole('button', { name: 'Salvar' })).toBeInTheDocument()
    expect(screen.queryByText(/18 anos/)).not.toBeInTheDocument()
    expect(document.querySelector('.entry')).toBeNull()
  })
})

describe('acessibilidade das telas', () => {
  it.each([
    ['página inicial', '/', ANONYMOUS],
    ['privacidade', '/privacidade', ANONYMOUS],
    ['termos', '/termos', ANONYMOUS],
    ['entrar', '/entrar', ANONYMOUS],
    ['e-mail', '/entrar/email', ANONYMOUS],
    ['link', '/entrar/link#t=x', ANONYMOUS],
    ['e-mail enviado, com o código', '/entrar/email/enviado', ANONYMOUS],
    ['perfil', '/perfil', { 'GET /api/me': { status: 200, body: LIA } }],
    ['nome', '/perfil/nome', { 'GET /api/me': { status: 200, body: LIA } }],
    ['primeiro nome', '/perfil/nome', { 'GET /api/me': { status: 200, body: { ...LIA, name: null } } }],
    ['site fora do ar', '/', { 'GET /api/me': { status: 503 } }],
    ['convite que não vale mais', `/c/${INVITE_TOKEN}`, { ...ANONYMOUS, [`GET /api/invites/${INVITE_TOKEN}`]: { status: 404 } }],
    ['instalar', '/perfil/instalar', { 'GET /api/me': { status: 200, body: LIA } }],
    ['início', '/', { 'GET /api/me': { status: 200, body: LIA }, 'GET /api/groups': { status: 200, body: SUMMARIES } }],
    ['racha novo', '/novo/rapido', { 'GET /api/me': { status: 200, body: LIA } }],
    ['racha: resumo', `/rachas/${BAR.id}`, SIGNED_IN],
    ['racha: pessoas', `/rachas/${BAR.id}/pessoas`, SIGNED_IN],
    ['racha: histórico', `/rachas/${BAR.id}/historico`, SIGNED_IN],
    ['pessoa', `/rachas/${BAR.id}/pessoas/0193f0b2-0000-7000-8000-00000000a002`, SIGNED_IN],
    ['configurações', `/rachas/${BAR.id}/configuracoes`, SIGNED_IN],
    ['convite', `/c/${INVITE_TOKEN}`, { ...ANONYMOUS, [`GET /api/invites/${INVITE_TOKEN}`]: { status: 200, body: INVITE_PREVIEW } }],
  ])('a tela %s não tem violações da WCAG 2.2 AA', async (_, path, routes) => {
    // A tela do e-mail enviado precisa de um pedido em andamento
    if (path === '/entrar/email/enviado') rememberPendingLogin('lia@exemplo.com')
    mockApi({ ...routes })
    const { container } = start(path)
    await waitFor(() => expect(container.querySelector('h1')).not.toBeNull())
    expect(await axeViolations(container)).toEqual([])
  })
})
