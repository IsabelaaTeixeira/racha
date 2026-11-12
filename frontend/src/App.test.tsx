import { render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import App from './App.tsx'

describe('App', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('mostra a API online quando /api/health responde 200', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('{}', { status: 200 })))
    render(<App />)
    expect(await screen.findByText('API: online')).toBeInTheDocument()
  })

  it('mostra a API fora do ar quando /api/health responde 503', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('{}', { status: 503 })))
    render(<App />)
    expect(await screen.findByText('API: fora do ar')).toBeInTheDocument()
  })

  it('mostra a API fora do ar quando a requisição falha', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))
    render(<App />)
    expect(await screen.findByText('API: fora do ar')).toBeInTheDocument()
  })
})
