// Quem mantém o Racha e responde pelos dados (o controlador, na LGPD), num lugar só: a
// privacidade e os termos leem daqui. O nome vem abreviado (decisão de 23/12/2026). Quando
// houver uma página pessoal, basta preencher url, e o nome vira um link nas duas páginas.
type Controller = { name: string; url: string | null }

export const CONTROLLER: Controller = { name: 'Isabela T.', url: null }

// O canal para pedidos sobre os dados, dúvidas e denúncias de abuso
export const CONTACT_EMAIL = 'contato@racha.dev'

// A data da última mudança de cada página, no formato AAAA-MM-DD. Mudou o texto, muda a data.
export const PRIVACY_UPDATED_AT = '2026-12-26'
export const TERMS_UPDATED_AT = '2026-12-23'
