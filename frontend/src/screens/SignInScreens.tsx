import { useEffect, useId, useState, type FormEvent } from 'react'
import { accountsApi, isEmail, type Providers } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import { Button, ErrorText, Explain, Heading, HelpText, Label, LinkButton, TextField } from '../components/ui/index.ts'
import { navigate, useLocation } from '../router/router.ts'
import { useSession } from '../session/context.ts'
import { BackHeader, Screen } from './Screen.tsx'

const EMAIL_SHAPE_ERROR = 'Confere o e-mail: ele precisa de um @ e de um domínio, como voce@exemplo.com.'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// O e-mail digitado viaja entre as telas no estado do histórico, não na URL
function emailFromState(state: unknown): string | undefined {
  return state && typeof state === 'object' && 'email' in state && typeof state.email === 'string' ? state.email : undefined
}

// Entrar: a primeira tela de quem não está conectado (tela 19 do protótipo)
export function SignInScreen() {
  const [providers, setProviders] = useState<Providers | null>(null)
  // A API volta para /entrar?erro=google quando a pessoa cancela no Google ou algo não confere
  const [googleFailed] = useState(() => new URLSearchParams(window.location.search).get('erro') === 'google')

  useEffect(() => {
    accountsApi.providers().then(setProviders, () => setProviders({ google: false }))
    if (window.location.search) window.history.replaceState(null, '', '/entrar')
  }, [])

  const google = providers?.google === true
  return (
    <Screen
      bodyClassName="items-center justify-center gap-2.5 text-center"
      footer={
        <>
          {googleFailed && (
            <ErrorText role="alert" className="text-center">
              Não deu pra entrar com o Google. Tente de novo ou receba um link no e-mail.
            </ErrorText>
          )}
          {google && <Button onClick={() => window.location.assign('/api/auth/google')}>Entrar com Google</Button>}
          {/* Sem o Google, o e-mail é a ação principal da tela */}
          <Button variant={google ? 'light' : 'primary'} onClick={() => navigate('/entrar/email')}>
            Receber link no e-mail
          </Button>
          <HelpText className="text-center text-[13px]">Primeira vez? Entrar já cria a sua conta.</HelpText>
        </>
      }
    >
      <h1 className="m-0 font-display text-[56px] font-extrabold">Racha</h1>
      <p className="m-0 font-display text-[22px] font-semibold">A conta, sem treta.</p>
      <HelpText>Divide a conta, mostra quem deve quanto e gera o Pix.</HelpText>
    </Screen>
  )
}

// Qual é o seu e-mail? (tela 44 do protótipo)
export function EmailSignInScreen() {
  const { state } = useLocation()
  const id = useId()
  const [email, setEmail] = useState(() => emailFromState(state) ?? '')
  const [error, setError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)
  const valid = isEmail(email)
  const showShapeError = email.trim() !== '' && !valid

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!valid || sending) return
    setSending(true)
    setError(null)
    const normalized = email.trim().toLowerCase()
    try {
      await accountsApi.requestLink(normalized)
      navigate('/entrar/email/enviado', { state: { email: normalized } })
    } catch (failure) {
      setError(messageOf(failure))
      setSending(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate>
      <Screen
        header={<BackHeader title="Entrar com e-mail" backTo="/entrar" />}
        bodyClassName="pt-8"
        footer={
          <Button type="submit" disabled={!valid || sending}>
            Mandar o link
          </Button>
        }
      >
        <h1 className="m-0">
          <Label variant="question" htmlFor={`${id}-email`}>
            Qual é o seu e-mail?
          </Label>
        </h1>
        <TextField
          id={`${id}-email`}
          type="email"
          inputMode="email"
          autoComplete="email"
          placeholder="voce@exemplo.com"
          className="shadow-field"
          value={email}
          onChange={(event) => setEmail(event.target.value)}
          aria-invalid={showShapeError}
          aria-describedby={showShapeError ? `${id}-forma` : undefined}
        />
        {showShapeError && <ErrorText id={`${id}-forma`}>{EMAIL_SHAPE_ERROR}</ErrorText>}
        {error && <ErrorText role="alert">{error}</ErrorText>}
        <HelpText>
          A gente manda um link pra você entrar, sem senha. Se você ainda não tem conta, ela é criada quando você tocar no
          link.
        </HelpText>
      </Screen>
    </form>
  )
}

// Olha o seu e-mail (telas 45 e 46 do protótipo)
export function EmailSentScreen() {
  const email = emailFromState(useLocation().state)
  const [resent, setResent] = useState(false)
  const [resending, setResending] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // Sem o e-mail (ex.: a página foi aberta direto), volta para digitar
  useEffect(() => {
    if (!email) navigate('/entrar/email', { replace: true })
  }, [email])
  if (!email) return null

  async function resend() {
    if (!email || resending) return
    setResending(true)
    setError(null)
    try {
      await accountsApi.requestLink(email)
      setResent(true)
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setResending(false)
    }
  }

  return (
    <Screen header={<BackHeader title="Entrar com e-mail" backTo="/entrar/email" backState={{ email }} />}>
      <Heading>Olha o seu e-mail</Heading>
      <HelpText>
        Mandamos um link pra <strong>{email}</strong>. Ele vale por 15 minutos e só funciona uma vez.
      </HelpText>
      {import.meta.env.DEV && (
        <Explain>No desenvolvimento, o e-mail não é mandado: o link aparece no terminal da API.</Explain>
      )}
      <div className="flex flex-wrap gap-5">
        <LinkButton size="sm" onClick={resend} disabled={resending}>
          {resent ? 'Reenviado!' : 'Não chegou? Reenviar'}
        </LinkButton>
        <LinkButton size="sm" onClick={() => navigate('/entrar/email', { state: { email } })}>
          Usar outro e-mail
        </LinkButton>
      </div>
      {error && <ErrorText role="alert">{error}</ErrorText>}
    </Screen>
  )
}

// A tela que o link do e-mail abre. Entrar pede um toque: programas de segurança de e-mail
// abrem os links sozinhos para conferir, e um link de uso único seria gasto por eles.
export function LinkLandingScreen() {
  const { setUser } = useSession()
  // O token vem no fragmento (#t=...), que o navegador não manda para nenhum servidor
  const [token] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('t'))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // Tira o token da barra de endereço e do histórico assim que a tela abre
  useEffect(() => {
    if (window.location.hash) window.history.replaceState(null, '', '/entrar/link')
  }, [])

  async function enter() {
    if (!token || busy) return
    setBusy(true)
    setError(null)
    try {
      const { user, created } = await accountsApi.verifyLink(token)
      setUser(user)
      navigate(created || !user.name ? '/perfil/nome' : '/', { replace: true })
    } catch (failure) {
      setError(messageOf(failure))
      setBusy(false)
    }
  }

  const usable = token !== null && error === null
  return (
    <Screen
      footer={
        usable ? (
          <Button onClick={enter} disabled={busy}>
            Entrar no Racha
          </Button>
        ) : (
          <Button onClick={() => navigate('/entrar/email')}>Pedir outro link</Button>
        )
      }
    >
      <Heading>Entrar no Racha</Heading>
      {token === null && <ErrorText>Esse link está incompleto. Peça um novo.</ErrorText>}
      {error && <ErrorText role="alert">{error}</ErrorText>}
      {usable && (
        <HelpText>Toque no botão pra entrar. Se não foi você que pediu o link, é só fechar esta página.</HelpText>
      )}
    </Screen>
  )
}
