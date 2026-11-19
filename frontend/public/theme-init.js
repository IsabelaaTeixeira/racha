// Aplica o tema antes da primeira pintura, para a tela não piscar no claro quem usa o
// escuro. Fica num arquivo próprio porque a política de segurança do site (CSP) não
// permite scripts escritos dentro do HTML. A chave é a mesma de src/theme/theme.ts.
;(function () {
  var preference = null
  try {
    preference = window.localStorage.getItem('racha.theme')
  } catch {
    preference = null
  }
  var dark =
    preference === 'dark' ||
    (preference !== 'light' &&
      typeof window.matchMedia === 'function' &&
      window.matchMedia('(prefers-color-scheme: dark)').matches)
  document.documentElement.setAttribute('data-theme', dark ? 'dark' : 'light')
})()
