import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { navigate } from '../router/router.ts'
import { canReload, isOutdated, registerServiceWorker, reloadWhenSafe } from './serviceWorker.ts'

const HTML = '<script type="module" src="/assets/index-novo.js"></script><link rel="stylesheet" href="/assets/index-novo.css">'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(HTML)))
})

afterEach(() => {
  vi.unstubAllGlobals()
  window.history.replaceState(null, '', '/')
})

describe('a página ficou velha?', () => {
  it('não, se o index.html novo cita os arquivos dela', async () => {
    expect(await isOutdated(['/assets/index-novo.js', '/assets/index-novo.css'])).toBe(false)
  })

  it('sim, se algum arquivo dela saiu do index.html, mesmo que só o CSS', async () => {
    expect(await isOutdated(['/assets/index-novo.js', '/assets/index-velho.css'])).toBe(true)
  })

  it('na dúvida (o servidor não respondeu bem), não', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('erro', { status: 502 })))
    expect(await isOutdated(['/assets/index-velho.js'])).toBe(false)
  })
})

describe('recarregar para a versão nova', () => {
  it('numa tela sem nada digitado, recarrega na hora', () => {
    window.history.replaceState(null, '', '/')
    const reload = vi.fn()
    reloadWhenSafe(reload)
    expect(reload).toHaveBeenCalledOnce()
  })

  it('no meio de uma despesa, espera a pessoa voltar a uma tela que permita, e recarrega uma vez', () => {
    window.history.replaceState(null, '', '/rachas/1/contas/nova')
    const reload = vi.fn()
    reloadWhenSafe(reload)
    navigate('/perfil/nome')
    expect(reload).not.toHaveBeenCalled()
    navigate('/')
    navigate('/encerrados')
    expect(reload).toHaveBeenCalledOnce()
  })

  it('um service worker novo que serve a mesma versão da página não recarrega nada', async () => {
    const container = Object.assign(new EventTarget(), { register: vi.fn(async () => ({ update: vi.fn() })) })
    registerServiceWorker(container as unknown as ServiceWorkerContainer)
    const listening = vi.spyOn(window, 'addEventListener')
    container.dispatchEvent(new Event('controllerchange'))
    await vi.waitFor(() => expect(fetch).toHaveBeenCalledWith('/index.html'))
    await Promise.resolve()
    expect(listening).not.toHaveBeenCalledWith('racha:navigate', expect.anything())
  })
})

describe('as telas que podem recarregar sozinhas', () => {
  it.each(['/', '/entrar', '/privacidade', '/encerrados', '/r/codigo-do-link-12345678'])('%s pode', (path) => {
    expect(canReload(path)).toBe(true)
  })

  it.each(['/entrar/email', '/entrar/email/enviado', '/entrar/link', '/c/convite', '/novo/rapido', '/perfil/nome', '/rachas/1/contas/nova'])(
    '%s não pode: a pessoa pode ter digitado ou escolhido algo',
    (path) => {
      expect(canReload(path)).toBe(false)
    },
  )
})
