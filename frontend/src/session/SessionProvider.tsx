import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { accountsApi, type User } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import { SessionContext, type SessionState } from './context.ts'

// Sabe quem está conectado, perguntando à API (/api/me) ao abrir o app. O cookie da sessão
// é HttpOnly: o site não consegue lê-lo, e é assim que tem que ser.
export function SessionProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<SessionState>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    let active = true
    accountsApi.me().then(
      (user) => active && setSession({ status: 'authenticated', user }),
      (error: unknown) => {
        if (!active) return
        const anonymous = error instanceof ApiError && error.status === 401
        setSession({ status: anonymous ? 'anonymous' : 'unavailable' })
      },
    )
    return () => {
      active = false
    }
  }, [attempt])

  const setUser = useCallback((user: User) => setSession({ status: 'authenticated', user }), [])

  const retry = useCallback((options?: { quiet?: boolean }) => {
    if (!options?.quiet) setSession({ status: 'loading' })
    setAttempt((n) => n + 1)
  }, [])

  const signOut = useCallback(async () => {
    await accountsApi.logout()
    setSession({ status: 'anonymous' })
  }, [])

  const signOutEverywhere = useCallback(async () => {
    await accountsApi.logoutAll()
    setSession({ status: 'anonymous' })
  }, [])

  const forget = useCallback(() => setSession({ status: 'anonymous' }), [])

  const value = useMemo(
    () => ({ session, setUser, retry, signOut, signOutEverywhere, forget }),
    [session, setUser, retry, signOut, signOutEverywhere, forget],
  )
  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>
}
