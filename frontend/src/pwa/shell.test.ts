import { afterEach, describe, expect, it, vi } from 'vitest'
import { openShell, SHELL_TIMEOUT } from './shell.ts'

const page = (text: string, status = 200) => new Response(text, { status })
const cached = async () => page('guardada')

afterEach(() => {
  vi.useRealTimers()
})

describe('a página que abre', () => {
  it('com internet, é a do servidor, mesmo com outra guardada', async () => {
    const response = await openShell(async () => page('nova'), cached)
    expect(await response.text()).toBe('nova')
  })

  it('sem internet, é a guardada', async () => {
    const response = await openShell(() => Promise.reject(new TypeError('Failed to fetch')), cached)
    expect(await response.text()).toBe('guardada')
  })

  it('com o servidor fora do ar, é a guardada', async () => {
    const response = await openShell(async () => page('erro', 502), cached)
    expect(await response.text()).toBe('guardada')
  })

  it('com a rede lenta demais, desiste em 3 segundos e abre a guardada', async () => {
    vi.useFakeTimers()
    const never = (signal: AbortSignal) =>
      new Promise<Response>((_, reject) => signal.addEventListener('abort', () => reject(new Error('demorou'))))
    const opening = openShell(never, cached)
    await vi.advanceTimersByTimeAsync(SHELL_TIMEOUT)
    expect(await (await opening).text()).toBe('guardada')
  })

  it('sem nada guardado, a falha da rede aparece', async () => {
    await expect(openShell(() => Promise.reject(new TypeError('Failed to fetch')), async () => undefined)).rejects.toThrow()
  })
})
