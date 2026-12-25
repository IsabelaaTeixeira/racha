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

// A API respondeu que aquilo não existe (ou não vale mais). Sem internet, com muitas tentativas ou
// com a API fora do ar, não dá para saber: a tela oferece tentar de novo.
export function isNotFound(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404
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

// Um arquivo da API (ex.: os dados exportados), com o nome que ela sugere no Content-Disposition
export async function download(path: string): Promise<{ blob: Blob; fileName: string | null }> {
  let response: Response
  try {
    response = await fetch(path, { headers: { 'X-Racha': '1' }, credentials: 'same-origin' })
  } catch {
    throw new ApiError(0, OFFLINE_MESSAGE)
  }
  if (!response.ok) throw new ApiError(response.status, await errorMessage(response))
  return { blob: await response.blob(), fileName: fileNameOf(response.headers.get('Content-Disposition')) }
}

// filename="racha-dados-2026-12-22.json" (ou sem aspas). O nome vem da nossa API, mas só letras,
// números, ponto e traço passam, para nenhum nome estranho virar caminho no aparelho
function fileNameOf(disposition: string | null): string | null {
  const name = /filename="?([^";]+)"?/i.exec(disposition ?? '')?.[1]
  return name && /^[\w.-]+$/.test(name) ? name : null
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
