import { useEffect, useId, useState, type FormEvent } from 'react'
import { accountsApi, NAME_MAX_LENGTH } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import {
  Button,
  Card,
  ConfirmBox,
  EmptyState,
  ErrorText,
  Heading,
  HelpText,
  Label,
  LinkButton,
  Pill,
  SmallButton,
  TextField,
} from '../components/ui/index.ts'
import { promptInstall, useInstall } from '../pwa/install.ts'
import { useOnline } from '../pwa/online.ts'
import { navigate } from '../router/router.ts'
import { useSession } from '../session/context.ts'
import type { ThemePreference } from '../theme/theme.ts'
import { useTheme } from '../theme/useTheme.ts'
import { BackHeader, HomeHeader, Screen } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

function useUser() {
  const { session } = useSession()
  if (session.status !== 'authenticated') throw new Error('Tela só para quem está conectado')
  return session.user
}

// Como você quer aparecer nos rachas? Logo depois do primeiro login pelo e-mail (o Google já
// traz o nome) e quando a pessoa quer mudar o nome no perfil.
export function NameScreen() {
  const user = useUser()
  const { setUser } = useSession()
  const id = useId()
  const firstTime = !user.name
  const [name, setName] = useState(user.name ?? '')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const trimmed = name.trim()
  const valid = trimmed.length >= 1 && trimmed.length <= NAME_MAX_LENGTH

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!valid || saving) return
    setSaving(true)
    setError(null)
    try {
      setUser(await accountsApi.updateName(trimmed))
      navigate(firstTime ? '/' : '/perfil', { replace: firstTime })
    } catch (failure) {
      setError(messageOf(failure))
      setSaving(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate>
      <Screen
        header={firstTime ? undefined : <BackHeader title="Perfil" backTo="/perfil" />}
        bodyClassName="pt-8"
        footer={
          <Button type="submit" disabled={!valid || saving}>
            {firstTime ? 'Continuar' : 'Salvar'}
          </Button>
        }
      >
        <h1 className="m-0">
          <Label variant="question" htmlFor={`${id}-nome`}>
            Como você quer aparecer nos rachas?
          </Label>
        </h1>
        <TextField
          id={`${id}-nome`}
          size="lg"
          autoComplete="name"
          autoCapitalize="words"
          maxLength={NAME_MAX_LENGTH}
          value={name}
          onChange={(event) => setName(event.target.value)}
        />
        {error && <ErrorText role="alert">{error}</ErrorText>}
        <HelpText>É o nome que seus amigos veem nas contas e na hora do Pix.</HelpText>
      </Screen>
    </form>
  )
}

const APPEARANCE: Array<{ value: ThemePreference; label: string; description: string }> = [
  { value: 'system', label: 'Seguir o celular', description: 'Segue o modo claro ou escuro do celular.' },
  { value: 'light', label: 'Claro', description: 'Sempre claro, mesmo com o celular no escuro.' },
  { value: 'dark', label: 'Escuro', description: 'Sempre escuro, mesmo com o celular no claro.' },
]

// Perfil (tela 20 do protótipo). A chave Pix e os lembretes entram nos marcos deles.
export function ProfileScreen() {
  const user = useUser()
  const { signOut, signOutEverywhere } = useSession()
  const { preference, setPreference } = useTheme()
  const install = useInstall()
  const id = useId()
  const [confirmAll, setConfirmAll] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const current = APPEARANCE.find((a) => a.value === preference) ?? APPEARANCE[0]

  // O navegador abre a própria instalação; se ele não oferece, o passo a passo do aparelho
  async function installApp() {
    if (!(await promptInstall())) navigate('/perfil/instalar')
  }

  async function leave(action: () => Promise<void>) {
    setBusy(true)
    setError(null)
    try {
      await action()
      navigate('/entrar', { replace: true })
    } catch (failure) {
      setError(messageOf(failure))
      setBusy(false)
    }
  }

  return (
    <Screen
      header={<BackHeader title="Perfil" backTo="/" />}
      footer={
        <>
          {error && <ErrorText role="alert">{error}</ErrorText>}
          <Button variant="light" disabled={busy} onClick={() => leave(signOut)}>
            Sair
          </Button>
          {confirmAll ? (
            <ConfirmBox>
              <p className="m-0 text-[15px] font-bold">Sair de todos os aparelhos?</p>
              <p className="m-0 text-sm">
                Você sai neste e em todos os outros aparelhos em que entrou. Pra voltar, é só entrar de novo.
              </p>
              <Button variant="danger" disabled={busy} onClick={() => leave(signOutEverywhere)}>
                Sair de todos
              </Button>
              <LinkButton size="sm" className="self-center" onClick={() => setConfirmAll(false)}>
                Cancelar
              </LinkButton>
            </ConfirmBox>
          ) : (
            <div className="flex justify-center">
              <LinkButton onClick={() => setConfirmAll(true)}>Sair de todos os aparelhos</LinkButton>
            </div>
          )}
        </>
      }
    >
      <h1 className="sr-only">Perfil</h1>
      <Card className="flex flex-col gap-1 p-4">
        <span className="font-display text-2xl font-extrabold">{user.name}</span>
        <span className="text-sm text-ink-2">{user.email}</span>
        <LinkButton size="sm" className="self-start" onClick={() => navigate('/perfil/nome')}>
          Mudar o nome
        </LinkButton>
      </Card>
      <Card className="flex flex-col gap-2.5 px-3.5 pt-3 pb-3.5">
        <span className="flex flex-col gap-0.5">
          <span id={`${id}-aparencia`} className="text-[15px] font-bold">
            Aparência
          </span>
          <span className="text-[13px] text-ink-2">{current.description}</span>
        </span>
        <div role="group" aria-labelledby={`${id}-aparencia`} className="flex flex-wrap gap-2">
          {APPEARANCE.map((option) => (
            <Pill
              key={option.value}
              pressed={preference === option.value}
              onClick={() => setPreference(option.value)}
              className="px-2.5 text-sm"
            >
              {option.label}
            </Pill>
          ))}
        </div>
      </Card>
      {!install.installed && (
        <Card className="flex flex-col gap-2.5 px-3.5 pt-3 pb-3.5">
          <span className="flex flex-col gap-0.5">
            <span className="text-[15px] font-bold">Racha na tela inicial</span>
            <span className="text-[13px] text-ink-2">
              Instale para abrir o Racha como os outros apps, sem a barra do navegador.
            </span>
          </span>
          <SmallButton className="self-start" onClick={installApp}>
            Instalar o app
          </SmallButton>
        </Card>
      )}
    </Screen>
  )
}

// Início. Os rachas chegam no próximo marco; por enquanto, só o estado vazio, sem botões que
// ainda não levam a lugar nenhum.
export function HomeScreen() {
  const user = useUser()
  return (
    <Screen header={<HomeHeader />}>
      <Heading level={2}>Oi, {user.name}!</Heading>
      <EmptyState title="Nenhum racha ainda.">
        <HelpText>Os rachas que você criar ou em que entrar vão aparecer aqui.</HelpText>
      </EmptyState>
    </Screen>
  )
}

// A API não respondeu ao abrir o app. Sem internet, o app abre mesmo assim (o service worker
// guarda as telas), avisa e tenta de novo sozinho, sem mostrar nenhum dado guardado (decisão
// de 20/11/2026). Com internet, o Racha pode estar fora do ar.
const AUTO_RETRY_INTERVAL = 15_000

export function UnavailableScreen({ onRetry }: { onRetry: (options?: { quiet?: boolean }) => void }) {
  const online = useOnline()

  useEffect(() => {
    const retryQuietly = () => onRetry({ quiet: true })
    window.addEventListener('online', retryQuietly)
    const timer = window.setInterval(() => {
      if (document.visibilityState === 'visible' && navigator.onLine) retryQuietly()
    }, AUTO_RETRY_INTERVAL)
    return () => {
      window.removeEventListener('online', retryQuietly)
      window.clearInterval(timer)
    }
  }, [onRetry])

  return (
    <Screen footer={<Button onClick={() => onRetry()}>Tentar de novo</Button>}>
      {online ? (
        <>
          <Heading>Não deu pra abrir o Racha</Heading>
          <HelpText>
            Pode ser a internet daqui ou o Racha fora do ar por uns minutos. O app tenta de novo sozinho.
          </HelpText>
        </>
      ) : (
        <>
          <Heading>Sem internet</Heading>
          <HelpText>O Racha precisa de internet pra mostrar as contas. Quando a conexão voltar, ele abre sozinho.</HelpText>
        </>
      )}
    </Screen>
  )
}
