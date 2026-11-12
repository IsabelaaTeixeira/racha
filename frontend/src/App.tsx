import { useEffect, useState } from 'react'

type ApiStatus = 'verificando' | 'online' | 'fora do ar'

function App() {
  const [apiStatus, setApiStatus] = useState<ApiStatus>('verificando')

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
    <main className="flex min-h-screen flex-col items-center justify-center gap-4 bg-slate-50 px-4 text-slate-900">
      <h1 className="text-4xl font-bold">Racha</h1>
      <p className="text-center text-slate-600">
        Divisão de despesas entre amigos. Em construção.
      </p>
      <p role="status" className="rounded-full bg-white px-4 py-1 text-sm shadow">
        API: {apiStatus}
      </p>
    </main>
  )
}

export default App
