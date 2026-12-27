import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { SessionContext, type SessionContextValue } from '../session/context.ts'
import { PrivacyScreen, TermsScreen } from './LegalScreens.tsx'

// Com a página pessoal preenchida em src/site.ts, o nome de quem mantém o Racha vira um link
vi.mock('../site.ts', async (original) => ({
  ...(await original<typeof import('../site.ts')>()),
  CONTROLLER: { name: 'Isabela T.', url: 'https://exemplo.com/isabela' },
}))

const anonymous: SessionContextValue = {
  session: { status: 'anonymous' },
  setUser: () => {},
  retry: () => {},
  signOut: async () => {},
  signOutEverywhere: async () => {},
  forget: () => {},
}

describe('quem mantém o Racha', () => {
  it.each([
    ['privacidade', <PrivacyScreen key="p" />],
    ['termos', <TermsScreen key="t" />],
  ])('na %s, o nome leva à página pessoal quando ela existe', (_, page) => {
    render(<SessionContext.Provider value={anonymous}>{page}</SessionContext.Provider>)
    expect(screen.getByRole('link', { name: 'Isabela T.' })).toHaveAttribute('href', 'https://exemplo.com/isabela')
  })
})

// O link de consulta entrega o copia e cola, que contém a chave Pix inteira (LinkEndpoints.cs).
// A página precisa dizer isso no resumo e no texto.
describe('o que a privacidade diz do link de consulta', () => {
  it('avisa que quem tem o link vê a chave Pix de quem recebe', () => {
    render(<SessionContext.Provider value={anonymous}><PrivacyScreen /></SessionContext.Provider>)
    expect(screen.getByText(/a chave Pix de quem tem a receber/)).toHaveTextContent(/link de consulta/)
    expect(screen.getByText(/a chave Pix de quem tem a receber/)).toHaveTextContent(/avisa se ela mudou nos últimos 7 dias/)
    expect(screen.getByText(/^Com as pessoas dos seus rachas/)).toHaveTextContent(/link de consulta/)
  })
})

// A região do servidor (deploy/README.md): se ela mudar, a página muda junto
describe('o que a privacidade diz de onde ficam os dados', () => {
  it('avisa que o servidor fica no Chile, no resumo e no texto', () => {
    render(<SessionContext.Provider value={anonymous}><PrivacyScreen /></SessionContext.Provider>)
    expect(screen.getByText(/^Com as pessoas dos seus rachas/)).toHaveTextContent(/O servidor fica no Chile/)
    expect(screen.getByText(/^E com os serviços que mantêm o app no ar/)).toHaveTextContent(
      /O servidor, que guarda os dados do app, fica no Chile/,
    )
  })
})
