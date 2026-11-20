// Acesso à API. Todo pedido leva o cabeçalho X-Racha: a API recusa pedidos que mudam dados
// sem ele (proteção contra CSRF). O cookie da sessão vai sozinho, porque é o mesmo site.

export class ApiError extends Error {
  readonly status: number

  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

const OFFLINE_MESSAGE = 'Não deu pra falar com o Racha. Confere a internet e tente de novo.'
const GENERIC_MESSAGE = 'Algo deu errado do nosso lado. Tente de novo daqui a pouco.'

export async function api<T>(path: string, options: { method?: string; body?: unknown } = {}): Promise<T> {
  const headers: Record<string, string> = { 'X-Racha': '1', Accept: 'application/json' }
  if (options.body !== undefined) headers['Content-Type'] = 'application/json'

  let response: Response
  try {
    response = await fetch(path, {
      method: options.method ?? 'GET',
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      credentials: 'same-origin',
    })
  } catch {
    throw new ApiError(0, OFFLINE_MESSAGE)
  }

  if (!response.ok) throw new ApiError(response.status, await errorMessage(response))
  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}

// As respostas de erro da API trazem { error: "mensagem pronta para a tela" }
async function errorMessage(response: Response): Promise<string> {
  try {
    const body = (await response.json()) as { error?: unknown }
    if (typeof body.error === 'string' && body.error) return body.error
  } catch {
    // Sem corpo JSON (ex.: 401 ou 500 sem mensagem)
  }
  return GENERIC_MESSAGE
}
