import { useId, useState, type FormEvent } from 'react'
import { NAME_MAX_LENGTH } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import { cleanName, duplicateNameMessage, groupsApi, nameKey, type Group, type Member } from '../api/groups.ts'
import {
  Badge,
  Button,
  Card,
  ConfirmBox,
  ErrorText,
  Heading,
  HelpText,
  Label,
  LinkButton,
  SmallButton,
  TextField,
} from '../components/ui/index.ts'
import { useGroup } from '../groups/useGroup.ts'
import { navigate } from '../router/router.ts'
import { groupPath } from '../routes.ts'
import { BackHeader, Screen } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// Quando o racha não abre (não existe, ou a pessoa não está mais nele)
function Unavailable({ message }: { message: string }) {
  return (
    <Screen
      header={<BackHeader title="Racha" backTo="/" />}
      footer={<Button onClick={() => navigate('/')}>Voltar ao início</Button>}
    >
      <Heading>Não deu pra abrir o racha</Heading>
      <HelpText>{message}</HelpText>
    </Screen>
  )
}

function replaceMember(group: Group, member: Member): Group {
  return { ...group, members: group.members.map((m) => (m.id === member.id ? member : m)) }
}

// A tela de uma pessoa do racha (escolha de 20/11/2026): o que dá para fazer com ela fica aqui,
// e a lista da aba Pessoas fica limpa
export function PersonScreen({ id, memberId }: { id: string; memberId: string }) {
  const { group, setGroup, error } = useGroup(id)
  const backTo = groupPath(id, 'pessoas')

  if (error) return <Unavailable message={error} />
  if (!group) return null

  const member = group.members.find((m) => m.id === memberId)
  if (!member) {
    return (
      <Screen
        header={<BackHeader title={group.name} backTo={backTo} />}
        footer={<Button onClick={() => navigate(backTo, { replace: true })}>Ver quem tá no racha</Button>}
      >
        <Heading>Essa pessoa não está mais no racha</Heading>
      </Screen>
    )
  }

  const isYou = member.id === group.you
  const youAreAdmin = group.members.some((m) => m.id === group.you && m.isAdmin)

  return (
    <Screen header={<BackHeader title={group.name} backTo={backTo} />}>
      <div className="flex flex-col gap-1.5">
        <Heading>{member.name}</Heading>
        <span className="flex flex-wrap gap-1.5">
          {member.isAdmin && <Badge variant="blue">admin</Badge>}
          <Badge>{isYou ? 'você' : member.hasAccount ? 'tem conta' : 'sem conta'}</Badge>
        </span>
      </div>
      {/* O nome de quem não tem conta, qualquer pessoa corrige; o de quem tem, só ela mesma */}
      {(isYou || !member.hasAccount) && (
        <RenameCard group={group} member={member} onRenamed={(m) => setGroup(replaceMember(group, m))} />
      )}
      {youAreAdmin && !isYou && (
        <AdminActions group={group} member={member} onChanged={(m) => setGroup(replaceMember(group, m))} />
      )}
      {youAreAdmin && isYou && (
        <OwnAdminRole group={group} member={member} onChanged={(m) => setGroup(replaceMember(group, m))} />
      )}
    </Screen>
  )
}

function RenameCard({ group, member, onRenamed }: { group: Group; member: Member; onRenamed: (member: Member) => void }) {
  const isYou = member.id === group.you
  const id = useId()
  const [name, setName] = useState(member.name)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [saved, setSaved] = useState('')

  async function save(event: FormEvent) {
    event.preventDefault()
    const clean = cleanName(name)
    if (!clean || busy || clean === member.name) return
    if (group.members.some((m) => m.id !== member.id && nameKey(m.name) === nameKey(clean))) {
      setError(duplicateNameMessage(clean))
      return
    }
    setBusy(true)
    setError(null)
    setSaved('')
    try {
      onRenamed(await groupsApi.renameMember(group.id, member.id, clean))
      setSaved('Nome salvo.')
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Card className="p-3.5">
      <form onSubmit={save} className="flex flex-col gap-2" noValidate>
        <Label htmlFor={`${id}-nome`}>{isYou ? 'O seu nome neste racha' : 'Nome no racha'}</Label>
        <TextField
          id={`${id}-nome`}
          size="sm"
          autoComplete="off"
          maxLength={NAME_MAX_LENGTH}
          value={name}
          onChange={(event) => setName(event.target.value)}
          aria-invalid={error !== null}
          aria-describedby={error ? `${id}-erro` : undefined}
        />
        {error && (
          <ErrorText id={`${id}-erro`} role="alert">
            {error}
          </ErrorText>
        )}
        {isYou && <HelpText>Muda só aqui. O nome do seu perfil continua o mesmo.</HelpText>}
        <div className="flex items-center gap-3">
          <SmallButton type="submit" disabled={busy || !cleanName(name) || cleanName(name) === member.name}>
            Salvar
          </SmallButton>
          <p role="status" className="m-0 text-sm font-semibold empty:hidden">
            {saved}
          </p>
        </div>
      </form>
    </Card>
  )
}

// O que um admin faz com outra pessoa: tornar admin e tirar do racha. Um admin não tira
// outro admin (decisão de 20/11/2026)
function AdminActions({ group, member, onChanged }: { group: Group; member: Member; onChanged: (member: Member) => void }) {
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [status, setStatus] = useState('')

  if (member.isAdmin) {
    return (
      <>
        <HelpText>
          {member.name} também é admin. Um admin não tira outro: cada admin deixa a função por conta própria.
        </HelpText>
        {/* Logo depois de "Tornar admin", a confirmação continua aqui para ser lida */}
        <p role="status" className="m-0 text-sm font-semibold empty:hidden">
          {status}
        </p>
      </>
    )
  }

  async function grant() {
    setBusy(true)
    setError(null)
    try {
      await groupsApi.grantAdmin(group.id, member.id)
      onChanged({ ...member, isAdmin: true })
      setStatus(`${member.name} agora é admin.`)
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setBusy(false)
    }
  }

  async function remove() {
    setBusy(true)
    setError(null)
    try {
      await groupsApi.removeMember(group.id, member.id)
      navigate(groupPath(group.id, 'pessoas'), { replace: true })
    } catch (failure) {
      setError(messageOf(failure))
      setBusy(false)
    }
  }

  return (
    <div className="flex flex-col gap-3">
      {member.hasAccount && (
        <Button variant="light" disabled={busy} onClick={grant}>
          Tornar admin
        </Button>
      )}
      {confirming ? (
        <ConfirmBox>
          <p className="m-0 text-[15px] font-bold">Tirar {member.name} do racha?</p>
          <p className="m-0 text-sm">
            {member.hasAccount
              ? `${member.name} perde o acesso ao racha. O nome continua aqui, sem conta, e dá pra entrar de novo pelo convite.`
              : 'O nome sai da lista do racha.'}
          </p>
          <Button variant="danger" disabled={busy} onClick={remove}>
            Sim, tirar
          </Button>
          <LinkButton size="sm" className="self-center" onClick={() => setConfirming(false)}>
            Cancelar
          </LinkButton>
        </ConfirmBox>
      ) : (
        <div className="flex justify-center">
          <LinkButton onClick={() => setConfirming(true)}>Tirar do racha</LinkButton>
        </div>
      )}
      {error && <ErrorText role="alert">{error}</ErrorText>}
      <p role="status" className="m-0 text-sm font-semibold empty:hidden">
        {status}
      </p>
    </div>
  )
}

// Deixar de ser admin: só a própria pessoa, e só se sobrar outro admin
function OwnAdminRole({ group, member, onChanged }: { group: Group; member: Member; onChanged: (member: Member) => void }) {
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const otherAdmin = group.members.some((m) => m.id !== member.id && m.isAdmin && m.hasAccount)

  if (!otherAdmin) {
    return <HelpText>Só você é admin. Para deixar a função, torne outra pessoa admin antes.</HelpText>
  }

  async function leave() {
    setBusy(true)
    setError(null)
    try {
      await groupsApi.leaveAdmin(group.id, member.id)
      onChanged({ ...member, isAdmin: false })
    } catch (failure) {
      setError(messageOf(failure))
      setBusy(false)
    }
  }

  return confirming ? (
    <ConfirmBox>
      <p className="m-0 text-[15px] font-bold">Deixar de ser admin?</p>
      <p className="m-0 text-sm">
        Você continua no racha, sem as ações de admin. Para voltar, outro admin precisa te tornar admin de novo.
      </p>
      <Button variant="danger" disabled={busy} onClick={leave}>
        Sim, deixar
      </Button>
      <LinkButton size="sm" className="self-center" onClick={() => setConfirming(false)}>
        Cancelar
      </LinkButton>
      {error && <ErrorText role="alert">{error}</ErrorText>}
    </ConfirmBox>
  ) : (
    <div className="flex justify-center">
      <LinkButton onClick={() => setConfirming(true)}>Deixar de ser admin</LinkButton>
    </div>
  )
}

// A engrenagem do racha. Por enquanto, sair e apagar; os outros itens do protótipo (simplificar
// dívidas, link de consulta, lembretes, encerrar) entram nos marcos deles, sem botão sem destino
export function SettingsScreen({ id }: { id: string }) {
  const { group, error } = useGroup(id)
  const [confirmingLeave, setConfirmingLeave] = useState(false)
  const [confirmingDelete, setConfirmingDelete] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  if (error) return <Unavailable message={error} />
  if (!group) return null
  const current = group
  const isAdmin = current.members.some((m) => m.id === current.you && m.isAdmin)

  async function run(action: () => Promise<void>, notice: string) {
    setBusy(true)
    setFailure(null)
    try {
      await action()
      navigate('/', { replace: true, state: { notice } })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  return (
    <Screen header={<BackHeader title={current.name} backTo={groupPath(current.id)} />}>
      <Heading>Configurações</Heading>
      {confirmingLeave ? (
        <ConfirmBox>
          <p className="m-0 text-[15px] font-bold">Sair do racha?</p>
          <p className="m-0 text-sm">Você deixa de ver o racha, e o seu saldo continua lá, no seu nome.</p>
          <Button
            variant="danger"
            disabled={busy}
            onClick={() =>
              run(
                () => groupsApi.leave(current.id),
                `Você saiu de ${current.name}. O seu saldo continua lá, no seu nome.`,
              )
            }
          >
            Sim, sair
          </Button>
          <LinkButton size="sm" className="self-center" onClick={() => setConfirmingLeave(false)}>
            Cancelar
          </LinkButton>
        </ConfirmBox>
      ) : (
        <Button variant="light" onClick={() => setConfirmingLeave(true)}>
          Sair do racha
        </Button>
      )}
      {isAdmin &&
        (confirmingDelete ? (
          <ConfirmBox>
            <p className="m-0 text-[15px] font-bold">Apagar o racha {current.name} para todo mundo?</p>
            <p className="m-0 text-sm">O racha, as pessoas e o histórico somem, e não dá pra desfazer.</p>
            <Button
              variant="danger"
              disabled={busy}
              onClick={() => run(() => groupsApi.remove(current.id), `O racha ${current.name} foi apagado.`)}
            >
              Sim, apagar
            </Button>
            <LinkButton size="sm" className="self-center" onClick={() => setConfirmingDelete(false)}>
              Cancelar
            </LinkButton>
          </ConfirmBox>
        ) : (
          <Button variant="light" onClick={() => setConfirmingDelete(true)}>
            Apagar o racha
          </Button>
        ))}
      {failure && <ErrorText role="alert">{failure}</ErrorText>}
    </Screen>
  )
}
