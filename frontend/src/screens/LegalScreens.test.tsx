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
