import { useEffect, useId, useState, type FormEvent } from 'react'
import { accountsApi, NAME_MAX_LENGTH, type DeletionPreview, type GroupDeletion } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import {
  Button,
  Card,
  ConfirmBox,
  ErrorText,
  Heading,
  HelpText,
  Label,
  LinkButton,
  Pill,
  SmallButton,
  TextField,
} from '../components/ui/index.ts'
import { saveFile } from '../download.ts'
import { formatMoney } from '../money.ts'
import { promptInstall, useInstall } from '../pwa/install.ts'
import { useOnline } from '../pwa/online.ts'
import { navigate } from '../router/router.ts'
import { useSession } from '../session/context.ts'
import { forgetPendingDeletion, rememberPendingDeletion } from '../session/pendingDeletion.ts'
import type { ThemePreference } from '../theme/theme.ts'
import { useTheme } from '../theme/useTheme.ts'
import { OwnPixCard } from './PixScreens.tsx'
import { EntryScreen } from './EntryScreen.tsx'
import { BackHeader, Screen, ScreenLoading } from './Screen.tsx'
import { TermsNotice } from './SiteParts.tsx'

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
  // Decidido na abertura: ao salvar, o nome passa a existir, e a moldura não pode trocar
  const [firstTime] = useState(!user.name)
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

  const question = (
    <>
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
    </>
  )
  const button = (
    <Button type="submit" disabled={!valid || saving}>
      {firstTime ? 'Continuar' : 'Salvar'}
    </Button>
  )

  return (
    <form onSubmit={submit} noValidate>
      {firstTime ? (
        <EntryScreen
          theme="name"
          footer={
            <>
              {/* As contas de antes da frase confirmam aqui; a API guarda a data na primeira vez */}
              <TermsNotice action="continuar" />
              {button}
            </>
          }
        >
          {question}
        </EntryScreen>
      ) : (
        <Screen art="profile" header={<BackHeader title="Perfil" backTo="/perfil" />} bodyClassName="pt-8" footer={button}>
          {question}
        </Screen>
      )}
    </form>
  )
}

// Baixar os dados (decisão de 22/12/2026): um arquivo JSON, na hora, sem e-mail
function useDataExport() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function run() {
    setBusy(true)
    setError(null)
    try {
      const { blob, fileName } = await accountsApi.exportData()
      saveFile(blob, fileName ?? 'racha-dados.json')
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setBusy(false)
    }
  }

  return { busy, error, run }
}

const APPEARANCE: Array<{ value: ThemePreference; label: string; description: string }> = [
  // O claro vem primeiro: é como o app abre (decisão de 23/12/2026)
  { value: 'light', label: 'Claro', description: 'Sempre claro, mesmo com o celular no escuro.' },
  { value: 'dark', label: 'Escuro', description: 'Sempre escuro, mesmo com o celular no claro.' },
  { value: 'system', label: 'Seguir o celular', description: 'Segue o modo claro ou escuro do celular.' },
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
  const dataExport = useDataExport()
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
      art="profile"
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
      <OwnPixCard />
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
      <Card className="flex flex-col gap-2.5 px-3.5 pt-3 pb-3.5">
        <span className="flex flex-col gap-0.5">
          <span className="text-[15px] font-bold">Seus dados</span>
          <span className="text-[13px] text-ink-2">Baixe tudo o que o Racha guarda sobre você, num arquivo.</span>
        </span>
        <div className="flex flex-wrap items-center gap-4">
          <SmallButton disabled={dataExport.busy} onClick={dataExport.run}>
            Baixar os meus dados
          </SmallButton>
          <LinkButton size="sm" className="text-error" onClick={() => navigate('/perfil/excluir')}>
            Excluir a conta
          </LinkButton>
        </div>
        {dataExport.error && <ErrorText role="alert">{dataExport.error}</ErrorText>}
      </Card>
    </Screen>
  )
}

// O que muda em cada racha, numa frase por linha
function deletionLines(group: GroupDeletion): string[] {
  const lines = [
    ...group.youOwe.map((debt) => `Você deve ${formatMoney(debt.amount)} pra ${debt.name}.`),
    ...group.owedToYou.map((debt) => `${debt.name} te deve ${formatMoney(debt.amount)}.`),
  ]
  if (group.newAdmin) lines.push(`${group.newAdmin} vira admin.`)
  if (group.fate === 'deleted') lines.push('O racha é apagado junto: só você tinha conta nele, e ninguém deve nada.')
  if (group.fate === 'unattended') {
    lines.push('O racha fica sem ninguém com conta. Ele continua no link de consulta, e quem entrar pelo convite vira admin.')
  }
  if (lines.length === 0) lines.push('Nada pendente. O seu nome fica, sem conta.')
  return lines
}

// Excluir a conta (decisões de 22/12/2026): na hora, com login recente e aviso por e-mail. Antes
// da confirmação, a tela mostra o que muda em cada racha, inclusive o que ainda falta pagar.
export function DeleteAccountScreen() {
  const { forget, signOut } = useSession()
  const dataExport = useDataExport()
  const [preview, setPreview] = useState<DeletionPreview | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [confirming, setConfirming] = useState(false)
  const [reauth, setReauth] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  useEffect(() => {
    forgetPendingDeletion()
    let active = true
    accountsApi.deletionPreview().then(
      (loaded) => {
        if (!active) return
        setPreview(loaded)
        setReauth(!loaded.recentLogin)
      },
      (caught: unknown) => active && setLoadError(messageOf(caught)),
    )
    return () => {
      active = false
    }
  }, [])

  async function remove() {
    setBusy(true)
    setFailure(null)
    try {
      await accountsApi.deleteAccount()
      forget()
      navigate('/entrar', { replace: true, state: { notice: 'Sua conta foi excluída. Mandamos um aviso pro seu e-mail.' } })
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) {
        setReauth(true)
        setConfirming(false)
      } else {
        setFailure(messageOf(caught))
      }
      setBusy(false)
    }
  }

  // Sai desta sessão (antiga) e entra de novo: a sessão nova vale para excluir, e o app volta aqui
  async function signInAgain() {
    rememberPendingDeletion()
    try {
      await signOut()
    } finally {
      navigate('/entrar', { replace: true })
    }
  }

  const header = <BackHeader title="Perfil" backTo="/perfil" />
  if (loadError) {
    return (
      <Screen art="profile" header={header}>
        <Heading>Excluir a sua conta</Heading>
        <ErrorText role="alert">{loadError}</ErrorText>
      </Screen>
    )
  }
  if (!preview) return <ScreenLoading />
  const owed = preview.groups.some((g) => g.owedToYou.length > 0)

  return (
    <Screen
      art="profile"
      header={header}
      footer={
        reauth ? (
          <div className="flex flex-col gap-2" role="alert">
            <ErrorText>Por segurança, entre de novo antes de excluir a conta.</ErrorText>
            <Button variant="light" onClick={signInAgain}>
              Entrar de novo
            </Button>
          </div>
        ) : confirming ? (
          <ConfirmBox>
            <p className="m-0 text-[15px] font-bold">Excluir a sua conta agora?</p>
            <p className="m-0 text-sm">A conta sai na hora e não dá pra desfazer.</p>
            <Button variant="danger" disabled={busy} onClick={remove}>
              Sim, excluir
            </Button>
            <LinkButton size="sm" className="self-center" onClick={() => setConfirming(false)}>
              Cancelar
            </LinkButton>
            {failure && <ErrorText role="alert">{failure}</ErrorText>}
          </ConfirmBox>
        ) : (
          <Button variant="light" onClick={() => setConfirming(true)}>
            Excluir a minha conta
          </Button>
        )
      }
    >
      <Heading>Excluir a sua conta</Heading>
      <HelpText>A conta sai na hora, com o seu e-mail, o seu perfil e a sua chave Pix.</HelpText>
      <HelpText>
        O seu nome continua em cada racha, sem conta, com as contas e os saldos, pra ninguém perder o registro de
        quem deve a quem. Se quiser voltar, é só entrar de novo e assumir o seu nome pelo convite.
      </HelpText>
      <div className="flex flex-col items-start gap-1.5">
        <SmallButton disabled={dataExport.busy} onClick={dataExport.run}>
          Baixar os meus dados antes
        </SmallButton>
        {dataExport.error && <ErrorText role="alert">{dataExport.error}</ErrorText>}
      </div>
      {preview.groups.length > 0 && (
        <>
          <Heading level={2}>Nos seus rachas</Heading>
          {owed && preview.hasPixKey && (
            <p className="m-0 text-sm font-semibold">
              Sem a conta, quem te deve não vê mais a sua chave Pix: combine outro jeito de receber.
            </p>
          )}
          <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
            {preview.groups.map((group) => (
              <li key={group.id}>
                <Card className="flex flex-col gap-1 px-3.5 py-3">
                  <span className="text-[15px] font-bold">{group.name}</span>
                  {deletionLines(group).map((line) => (
                    <span key={line} className="text-sm">
                      {line}
                    </span>
                  ))}
                </Card>
              </li>
            ))}
          </ul>
        </>
      )}
    </Screen>
  )
}

// Início. Os rachas chegam no próximo marco; por enquanto, só o estado vazio, sem botões que
// ainda não levam a lugar nenhum.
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
    <EntryScreen theme="offline" footer={<Button onClick={() => onRetry()}>Tentar de novo</Button>}>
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
    </EntryScreen>
  )
}
