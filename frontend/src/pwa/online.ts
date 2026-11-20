import { useSyncExternalStore } from 'react'

// Se o aparelho está com internet, segundo o navegador. "Com internet" pode ainda assim não
// alcançar o Racha (rede do bar sem saída, servidor fora do ar), mas "sem internet" é certo.
function subscribe(onChange: () => void) {
  window.addEventListener('online', onChange)
  window.addEventListener('offline', onChange)
  return () => {
    window.removeEventListener('online', onChange)
    window.removeEventListener('offline', onChange)
  }
}

export function useOnline(): boolean {
  return useSyncExternalStore(subscribe, () => navigator.onLine)
}
