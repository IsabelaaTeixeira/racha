import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'

// Sem "globals: true" no Vitest, a Testing Library não limpa o DOM sozinha entre os testes
afterEach(() => {
  cleanup()
})

// O jsdom não rola a página: sem isto, cada troca de tela escreveria um erro no terminal
window.scrollTo = () => {}
