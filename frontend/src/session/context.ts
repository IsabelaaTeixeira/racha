import { createContext, useContext } from 'react'
import type { User } from '../api/accounts.ts'

export type SessionState =
  | { status: 'loading' }
  | { status: 'anonymous' }
  | { status: 'unavailable' }
  | { status: 'authenticated'; user: User }

export type SessionContextValue = {
  session: SessionState
  // Depois de um login ou de mudar o nome: a conta que a API devolveu
  setUser: (user: User) => void
  // quiet: tenta de novo sem trocar a tela enquanto espera (as tentativas automáticas)
  retry: (options?: { quiet?: boolean }) => void
  signOut: () => Promise<void>
  signOutEverywhere: () => Promise<void>
  // A conta foi excluída: a API já apagou a sessão, o site só esquece quem estava conectado
  forget: () => void
}

export const SessionContext = createContext<SessionContextValue | null>(null)

export function useSession(): SessionContextValue {
  const value = useContext(SessionContext)
  if (!value) throw new Error('useSession precisa estar dentro de <SessionProvider>')
  return value
}
