import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
// Fontes servidas pelo próprio site, só o subconjunto latino e os pesos usados.
// Buscar no Google seria bloqueado pela CSP e mandaria o IP de cada visitante para lá.
import '@fontsource/bitter/latin-600.css'
import '@fontsource/bitter/latin-800.css'
import '@fontsource/work-sans/latin-400.css'
import '@fontsource/work-sans/latin-500.css'
import '@fontsource/work-sans/latin-600.css'
import '@fontsource/work-sans/latin-700.css'
import './index.css'
import App from './App.tsx'
import { watchInstall } from './pwa/install.ts'
import { applyWaitingUpdate, registerServiceWorker } from './pwa/serviceWorker.ts'

// O navegador pode avisar que dá para instalar logo na abertura, antes da primeira tela
watchInstall()

// O service worker (app instalável, abre sem internet) só existe no site publicado: no
// npm run dev, ele guardaria arquivos velhos e atrapalharia o desenvolvimento
const serviceWorkers = import.meta.env.PROD && 'serviceWorker' in navigator ? navigator.serviceWorker : null

async function start() {
  // Uma versão nova que já baixou entra agora, na abertura, antes de qualquer tela
  if (serviceWorkers && (await applyWaitingUpdate(serviceWorkers).catch(() => false))) return

  const root = createRoot(document.getElementById('root')!)

  // A vitrine dos componentes existe só no desenvolvimento (npm run dev, em /vitrine).
  // No build de produção, import.meta.env.DEV vira false e esse código some do pacote.
  if (import.meta.env.DEV && window.location.pathname === '/vitrine') {
    void import('./dev/Showcase.tsx').then(({ Showcase }) =>
      root.render(
        <StrictMode>
          <Showcase />
        </StrictMode>,
      ),
    )
  } else {
    root.render(
      <StrictMode>
        <App />
      </StrictMode>,
    )
  }

  if (serviceWorkers) registerServiceWorker(serviceWorkers)
}

void start()
