// A página do app (o index.html) que o service worker entrega em cada abertura. Fica separado
// dele para ter teste.
//
// Com internet, é sempre a do servidor: ela aponta para os arquivos da versão mais nova, e quem já
// tinha aberto o site antes não vê uma versão velha (decisão de 27/12/2026). Sem internet, com o
// servidor fora do ar ou com a rede lenta demais, é a guardada, que abre com os arquivos guardados.
export const SHELL_TIMEOUT = 3000

export async function openShell(
  fromNetwork: (signal: AbortSignal) => Promise<Response>,
  fromCache: () => Promise<Response | undefined>,
): Promise<Response> {
  const limit = new AbortController()
  const timer = setTimeout(() => limit.abort(), SHELL_TIMEOUT)
  try {
    const response = await fromNetwork(limit.signal)
    if (response.ok) return response
    return (await fromCache()) ?? response
  } catch (failure) {
    const cached = await fromCache()
    if (cached) return cached
    throw failure
  } finally {
    clearTimeout(timer)
  }
}
