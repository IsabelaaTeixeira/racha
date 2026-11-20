import { afterEach, describe, expect, it, vi } from 'vitest'
import { applyWaitingUpdate } from './serviceWorker.ts'

// Um navigator.serviceWorker de mentira: com ou sem versão nova esperando, e um worker que
// assume (dispara controllerchange) ou trava ao receber o pedido
function fakeContainer({ waiting, controlled = true, activates = true }: { waiting: boolean; controlled?: boolean; activates?: boolean }) {
  const events = new EventTarget()
  const messages: unknown[] = []
  const worker = {
    postMessage(message: unknown) {
      messages.push(message)
      if (activates) events.dispatchEvent(new Event('controllerchange'))
    },
  }
  const container = Object.assign(events, {
    controller: controlled ? {} : null,
    getRegistration: async () => ({ waiting: waiting ? worker : null }),
  })
  return { container: container as unknown as ServiceWorkerContainer, messages }
}

afterEach(() => {
  vi.useRealTimers()
})

describe('versão nova na abertura do app', () => {
  it('com uma versão esperando, ela assume e a página recarrega antes de qualquer tela', async () => {
    const { container, messages } = fakeContainer({ waiting: true })
    const reload = vi.fn()
    expect(await applyWaitingUpdate(container, reload)).toBe(true)
    expect(messages).toEqual(['skip-waiting'])
    expect(reload).toHaveBeenCalledOnce()
  })

  it('sem versão esperando, o app abre normalmente', async () => {
    const { container } = fakeContainer({ waiting: false })
    const reload = vi.fn()
    expect(await applyWaitingUpdate(container, reload)).toBe(false)
    expect(reload).not.toHaveBeenCalled()
  })

  it('na primeira visita (nada controla a página ainda), não recarrega', async () => {
    const { container, messages } = fakeContainer({ waiting: true, controlled: false })
    const reload = vi.fn()
    expect(await applyWaitingUpdate(container, reload)).toBe(false)
    expect(messages).toEqual([])
    expect(reload).not.toHaveBeenCalled()
  })

  it('se a versão nova não assumir em 3 segundos, o app abre na atual', async () => {
    vi.useFakeTimers()
    const { container } = fakeContainer({ waiting: true, activates: false })
    const reload = vi.fn()
    const result = applyWaitingUpdate(container, reload)
    await vi.advanceTimersByTimeAsync(3000)
    expect(await result).toBe(false)
    expect(reload).not.toHaveBeenCalled()
  })
})
