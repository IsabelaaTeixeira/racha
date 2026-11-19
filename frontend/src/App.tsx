import { useEffect, useState } from 'react'
import { Chip, Heading, HelpText } from './components/ui/index.ts'
import { useTheme } from './theme/useTheme.ts'

type ApiStatus = 'verificando' | 'online' | 'fora do ar'

function App() {
  const [apiStatus, setApiStatus] = useState<ApiStatus>('verificando')
  useTheme()

  useEffect(() => {
    // Cancela a requisição se o componente sair da tela antes da resposta
    const controller = new AbortController()
    fetch('/api/health', { signal: controller.signal })
      .then((response) => setApiStatus(response.ok ? 'online' : 'fora do ar'))
      .catch(() => {
        if (!controller.signal.aborted) setApiStatus('fora do ar')
      })
    return () => controller.abort()
  }, [])

  return (
    <main className="flex min-h-screen flex-col items-center justify-center gap-4 bg-background px-5 text-ink">
      <Heading>Racha</Heading>
      <HelpText className="text-center">Divisão de despesas entre amigos. Em construção.</HelpText>
      <p role="status" className="m-0">
        <Chip variant={apiStatus === 'online' ? 'paid' : apiStatus === 'fora do ar' ? 'owing' : 'neutral'}>
          API: {apiStatus}
        </Chip>
      </p>
    </main>
  )
}

export default App
