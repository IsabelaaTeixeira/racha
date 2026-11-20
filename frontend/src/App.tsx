import { useEffect } from 'react'
import { navigate, useLocation } from './router/router.ts'
import { HomeScreen, NameScreen, ProfileScreen, UnavailableScreen } from './screens/AccountScreens.tsx'
import { InstallScreen } from './screens/InstallScreen.tsx'
import { EmailSentScreen, EmailSignInScreen, LinkLandingScreen, SignInScreen } from './screens/SignInScreens.tsx'
import { redirectFor, normalizePath } from './routes.ts'
import { useSession } from './session/context.ts'
import { SessionProvider } from './session/SessionProvider.tsx'
import { useTheme } from './theme/useTheme.ts'

function Routes() {
  const { session, retry } = useSession()
  const path = normalizePath(useLocation().pathname)
  const target = redirectFor(session, path)

  useEffect(() => {
    if (target) navigate(target, { replace: true })
  }, [target])

  if (session.status === 'loading' || target) return null
  if (session.status === 'unavailable') return <UnavailableScreen onRetry={retry} />

  switch (path) {
    case '/entrar':
      return <SignInScreen />
    case '/entrar/email':
      return <EmailSignInScreen />
    case '/entrar/email/enviado':
      return <EmailSentScreen />
    case '/entrar/link':
      return <LinkLandingScreen />
    case '/perfil':
      return <ProfileScreen />
    case '/perfil/nome':
      return <NameScreen />
    case '/perfil/instalar':
      return <InstallScreen />
    default:
      return <HomeScreen />
  }
}

export default function App() {
  useTheme()
  return (
    <SessionProvider>
      <Routes />
    </SessionProvider>
  )
}
