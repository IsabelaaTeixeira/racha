// De onde o service worker responde cada pedido do site. Fica separado dele para ter teste.
//   network: o navegador busca normalmente, e nada é guardado;
//   shell:   uma tela do app (/, /perfil, ...): a página do servidor ou, sem internet, a guardada;
//   cache:   um arquivo do site (JS, CSS, fonte, ícone): o guardado, ou a rede se não houver.
export type Route = 'network' | 'shell' | 'cache'

export function routeFor(url: URL, method: string, mode: RequestMode, origin: string): Route {
  if (method !== 'GET' || url.origin !== origin) return 'network'
  // A API nunca passa pelo cache: nenhum dado pessoal ou de dinheiro fica guardado no aparelho
  // (decisão de 20/11/2026). Isso vale também para o login com Google, que navega para /api.
  if (url.pathname === '/api' || url.pathname.startsWith('/api/')) return 'network'
  if (mode === 'navigate') return 'shell'
  return 'cache'
}
