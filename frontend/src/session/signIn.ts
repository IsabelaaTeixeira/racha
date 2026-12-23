import { useEffect, useState } from 'react'
import { accountsApi } from '../api/accounts.ts'
import { isStandalone } from '../pwa/install.ts'

// Onde começa quem não entrou: a página inicial no navegador, a tela de entrar no app instalado
export function signedOutStart(): string {
  return isStandalone() ? '/entrar' : '/'
}

// Se o login com o Google está ligado neste servidor. Até a resposta chegar (ou se ela
// falhar), só o e-mail aparece.
export function useGoogleSignIn(): boolean {
  const [google, setGoogle] = useState(false)
  useEffect(() => {
    let current = true
    accountsApi.providers().then(
      (providers) => {
        if (current) setGoogle(providers.google)
      },
      () => {},
    )
    return () => {
      current = false
    }
  }, [])
  return google
}
