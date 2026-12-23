import type { AnchorHTMLAttributes, MouseEvent } from 'react'
import { Button } from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { navigate } from '../router/router.ts'
import { CONTACT_EMAIL } from '../site.ts'

// Partes do site público (a página inicial, a privacidade e os termos) que as telas de
// entrar também usam.

type AnchorProps = Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'href'>

// Link para outra tela do app: é um <a> de verdade (abre em outra aba, copia o endereço), mas
// o clique simples troca de tela sem recarregar a página. "plain" tira o sublinhado, para a
// marca e o item da página atual; no meio de um texto, o sublinhado fica (a cor não basta).
export function TextLink({
  to,
  plain = false,
  className,
  onClick,
  children,
  ...props
}: AnchorProps & { to: string; plain?: boolean }) {
  function follow(event: MouseEvent<HTMLAnchorElement>) {
    onClick?.(event)
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
      return
    }
    event.preventDefault()
    navigate(to)
  }
  return (
    <a href={to} onClick={follow} className={cx(plain ? 'no-underline' : 'underline', className)} {...props}>
      {children}
    </a>
  )
}

// O e-mail de contato, que abre o app de e-mail
export function ContactLink({ className }: { className?: string }) {
  return (
    <a href={`mailto:${CONTACT_EMAIL}`} className={cx('underline', className)}>
      {CONTACT_EMAIL}
    </a>
  )
}

// O rodapé do site: privacidade, termos e contato
export function SiteFooter({ className }: { className?: string }) {
  const item = 'inline-block px-1 py-3 lg:px-0'
  return (
    <footer className={cx('border-t-2 border-dashed border-line', className)}>
      <nav
        aria-label="Rodapé"
        className="flex flex-wrap justify-center gap-x-3 text-[13px] font-semibold lg:justify-start lg:gap-x-5 lg:text-sm"
      >
        <TextLink to="/privacidade" className={item}>
          Privacidade
        </TextLink>
        <TextLink to="/termos" className={item}>
          Termos de uso
        </TextLink>
        <ContactLink className={item} />
      </nav>
    </footer>
  )
}

// A frase logo abaixo do que cria a conta (decisão de 23/12/2026): os botões de entrar e o
// "Continuar" do primeiro nome. A API guarda quando a pessoa confirmou.
export function TermsNotice({ action, className }: { action: 'entrar' | 'continuar'; className?: string }) {
  return (
    <p className={cx('m-0 text-[13px] leading-[1.45] text-ink-3', className)}>
      {action === 'entrar' ? 'Primeira vez? Entrar já cria a sua conta. Ao entrar, você' : 'Ao continuar, você'} confirma
      que tem 18 anos ou mais, concorda com os <TextLink to="/termos">termos de uso</TextLink> e leu a{' '}
      <TextLink to="/privacidade">política de privacidade</TextLink>.
    </p>
  )
}

// Os dois jeitos de entrar. Sem o Google, o e-mail é a ação principal.
export function SignInButtons({ google }: { google: boolean }) {
  return (
    <>
      {google && <Button onClick={() => window.location.assign('/api/auth/google')}>Entrar com Google</Button>}
      <Button variant={google ? 'light' : 'primary'} onClick={() => navigate('/entrar/email')}>
        Receber link no e-mail
      </Button>
    </>
  )
}
