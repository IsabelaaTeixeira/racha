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
