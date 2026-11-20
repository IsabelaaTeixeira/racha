import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { NAME_MAX_LENGTH } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import {
  cleanName,
  GROUP_NAME_MAX_LENGTH,
  groupsApi,
  MAX_PEOPLE,
  nameKey,
  type Group,
  type GroupKind,
  type GroupSummary,
  type HistoryEntry,
  type Member,
} from '../api/groups.ts'
import {
  Badge,
  Button,
  Card,
  ChevronLeftIcon,
  Chip,
  CloseIcon,
  EmptyState,
  ErrorText,
  GhostIconButton,
  Heading,
  HelpText,
  IconButton,
  Label,
  LinkButton,
  ListCard,
  PencilIcon,
  SmallButton,
  StepProgress,
  TabPanel,
  Tabs,
  Tag,
  TextField,
  type TabItem,
} from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { dayLabel, describeEvent } from '../groups/history.ts'
import { navigate } from '../router/router.ts'
import { groupPath, type GroupTab } from '../routes.ts'
import { useSession } from '../session/context.ts'
import { BackHeader, HomeHeader, Screen } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

const duplicateMessage = (name: string) => `Já tem ${name} no racha. Use outro nome, como “${name} B.”.`

// O botão azul de "Adicionar" ao lado do campo de nome (no criar e na aba Pessoas)
function AddButton({ disabled }: { disabled?: boolean }) {
  return (
    <button
      type="submit"
      disabled={disabled}
      data-surface="blue"
      className="h-[52px] shrink-0 cursor-pointer rounded-sm border-2 border-border bg-blue px-4 text-[15px] font-bold text-on-blue shadow-button disabled:cursor-not-allowed disabled:border-border-option disabled:bg-disabled disabled:text-on-disabled disabled:shadow-none"
    >
      Adicionar
    </button>
  )
}

// Início (tela 21 do protótipo): os dois botões grandes e os rachas abertos
const START: Record<GroupKind, { title: string; hint: string; path: string; className: string }> = {
  quick: {
    title: 'Racha rápido',
    hint: 'A conta na hora',
    path: '/novo/rapido',
    className: 'bg-mustard text-on-mustard shadow-button-primary',
  },
  ongoing: {
    title: 'Racha fixo',
    hint: 'Viagem, casa, república',
    path: '/novo/fixo',
    className: 'bg-blue text-on-blue shadow-button',
  },
}

function StartButton({ kind }: { kind: GroupKind }) {
  const start = START[kind]
  return (
    <button
      type="button"
      data-surface={kind === 'ongoing' ? 'blue' : undefined}
      onClick={() => navigate(start.path)}
      className={cx(
        'flex h-24 cursor-pointer flex-col items-start justify-between rounded-sm border-2 border-border p-3 text-left text-[17px] font-bold',
        start.className,
      )}
    >
      <span>{start.title}</span>
      <span className="text-[13px] font-medium">{start.hint}</span>
    </button>
  )
}

function GroupCard({ group }: { group: GroupSummary }) {
  return (
    <ListCard onClick={() => navigate(groupPath(group.id))}>
      <span className="flex w-full items-center gap-2">
        <span className="flex-grow text-base font-bold">{group.name}</span>
        <Tag kind={group.kind} />
      </span>
      <span className="text-[13px] text-ink-2">
        {group.people} pessoas · {group.kind === 'quick' ? '0 contas' : '0 despesas'}
      </span>
      <Chip variant="neutral" size="lg">
        Sem contas ainda
      </Chip>
    </ListCard>
  )
}

export function HomeScreen() {
  const [groups, setGroups] = useState<GroupSummary[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    let active = true
    groupsApi.list().then(
      (list) => active && setGroups(list),
      (failure: unknown) => active && setError(messageOf(failure)),
    )
    return () => {
      active = false
    }
  }, [attempt])

  function retry() {
    setError(null)
    setAttempt((n) => n + 1)
  }

  return (
    <Screen header={<HomeHeader />}>
      <Heading>E aí, quem vai rachar hoje?</Heading>
      <div className="grid grid-cols-2 gap-3.5">
        <StartButton kind="quick" />
        <StartButton kind="ongoing" />
      </div>
      <Heading level={2}>Abertos</Heading>
      {error ? (
        <>
          <ErrorText role="alert">{error}</ErrorText>
          <LinkButton size="sm" className="self-start" onClick={retry}>
            Tentar de novo
          </LinkButton>
        </>
      ) : groups === null ? null : groups.length === 0 ? (
        <HelpText>Nenhum racha aberto. Bora começar um?</HelpText>
      ) : (
        <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
          {groups.map((group) => (
            <li key={group.id}>
              <GroupCard group={group} />
            </li>
          ))}
        </ul>
      )}
    </Screen>
  )
}

// Novo racha (telas 22 e 23 do protótipo): o nome, depois quem está
const NEW_TEXTS: Record<
  GroupKind,
  { title: string; question: string; help: string; people: string; peopleHelp: string }
> = {
  quick: {
    title: 'Novo racha rápido',
    question: 'Onde é o rolê?',
    help: 'Pode ser o nome do bar, da festa ou do passeio.',
    people: 'Quem tá na mesa?',
    peopleHelp: 'Ninguém precisa baixar nada. No fim, você manda um link pra galera ver quanto deve.',
  },
  ongoing: {
    title: 'Novo racha fixo',
    question: 'Qual é o racha?',
    help: 'Ex.: a viagem, a casa, a república.',
    people: 'Quem tá no racha?',
    peopleHelp: 'Quem quiser acompanhar entra depois pelo link de convite.',
  },
}

function StepHeader({ title, step, onBack }: { title: string; step: number; onBack: () => void }) {
  return (
    <div className="flex flex-col gap-3">
      <div className="flex min-h-11 items-center gap-3">
        <IconButton label="Voltar" onClick={onBack}>
          <ChevronLeftIcon />
        </IconButton>
        <span className="flex-grow text-[15px] font-semibold">{title}</span>
      </div>
      <StepProgress current={step} total={2} />
    </div>
  )
}

export function NewGroupScreen({ kind }: { kind: GroupKind }) {
  const { session } = useSession()
  const yourName = session.status === 'authenticated' ? (session.user.name ?? '') : ''
  const texts = NEW_TEXTS[kind]
  const id = useId()
  const [step, setStep] = useState<1 | 2>(1)
  const [name, setName] = useState('')
  const [people, setPeople] = useState<string[]>([])
  const [person, setPerson] = useState('')
  const [personError, setPersonError] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)

  // Ao trocar de passo, o foco vai para a pergunta nova, como numa troca de tela
  const stepChanged = useRef(false)
  useEffect(() => {
    if (!stepChanged.current) return
    const title = document.querySelector<HTMLElement>('h1')
    title?.setAttribute('tabindex', '-1')
    title?.focus({ preventScroll: true })
  }, [step])

  function goTo(next: 1 | 2) {
    stepChanged.current = true
    setStep(next)
  }

  function continueToPeople(event: FormEvent) {
    event.preventDefault()
    if (cleanName(name)) goTo(2)
  }

  function addPerson(event: FormEvent) {
    event.preventDefault()
    const clean = cleanName(person)
    if (!clean) return
    if (clean.length > NAME_MAX_LENGTH) {
      setPersonError(`O nome pode ter até ${NAME_MAX_LENGTH} caracteres.`)
    } else if (nameKey(clean) === nameKey(yourName)) {
      setPersonError(`${clean} é o seu nome no racha. Se for outra pessoa, use outro nome, como “${clean} B.”.`)
    } else if (people.some((p) => nameKey(p) === nameKey(clean))) {
      setPersonError(`${clean} já está na lista.`)
    } else if (people.length + 1 >= MAX_PEOPLE) {
      setPersonError(`O racha pode ter até ${MAX_PEOPLE} pessoas.`)
    } else {
      setPeople([...people, clean])
      setPerson('')
      setPersonError(null)
    }
  }

  async function create() {
    if (people.length === 0 || creating) return
    setCreating(true)
    setError(null)
    try {
      const group = await groupsApi.create(cleanName(name), kind, people)
      navigate(groupPath(group.id), { replace: true })
    } catch (failure) {
      setError(messageOf(failure))
      setCreating(false)
    }
  }

  if (step === 1) {
    return (
      <form onSubmit={continueToPeople} noValidate>
        <Screen
          header={<StepHeader title={texts.title} step={1} onBack={() => navigate('/')} />}
          bodyClassName="pt-8"
          footer={
            <Button type="submit" disabled={!cleanName(name)}>
              Continuar
            </Button>
          }
        >
          <h1 className="m-0">
            <Label variant="question" htmlFor={`${id}-nome`}>
              {texts.question}
            </Label>
          </h1>
          <TextField
            id={`${id}-nome`}
            size="lg"
            autoComplete="off"
            maxLength={GROUP_NAME_MAX_LENGTH}
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
          <HelpText>{texts.help}</HelpText>
        </Screen>
      </form>
    )
  }

  return (
    <Screen
      header={<StepHeader title={texts.title} step={2} onBack={() => goTo(1)} />}
      footer={
        <>
          {error && <ErrorText role="alert">{error}</ErrorText>}
          <Button onClick={create} disabled={people.length === 0 || creating}>
            Criar racha
          </Button>
        </>
      }
    >
      <Heading>{texts.people}</Heading>
      <form onSubmit={addPerson} className="flex gap-2.5" noValidate>
        <TextField
          size="sm"
          className="min-w-0 flex-1"
          aria-label="Nome de quem vai entrar no racha"
          placeholder="Nome"
          autoComplete="off"
          value={person}
          onChange={(event) => setPerson(event.target.value)}
          aria-invalid={personError !== null}
          aria-describedby={personError ? `${id}-erro` : undefined}
        />
        <AddButton />
      </form>
      {personError && (
        <ErrorText id={`${id}-erro`} role="alert">
          {personError}
        </ErrorText>
      )}
      <ul className="m-0 flex list-none flex-col gap-2 p-0">
        <li>
          <Card className="flex min-h-[52px] items-center gap-2 px-3.5">
            <span className="flex-grow text-base font-bold">Você</span>
            <span className="text-xs text-ink-2">criou o racha</span>
          </Card>
        </li>
        {people.map((p) => (
          <li key={nameKey(p)}>
            <Card className="flex min-h-[52px] items-center gap-2 pr-0.5 pl-3.5">
              <span className="flex-grow text-base font-bold">{p}</span>
              <GhostIconButton label={`Tirar ${p} do racha`} onClick={() => setPeople(people.filter((q) => q !== p))}>
                <CloseIcon />
              </GhostIconButton>
            </Card>
          </li>
        ))}
      </ul>
      <HelpText>{texts.peopleHelp}</HelpText>
    </Screen>
  )
}

// A tela de um racha, com as abas (tela 24 em diante do protótipo)
const TABS: Record<GroupKind, ReadonlyArray<TabItem<GroupTab>>> = {
  quick: [
    { id: 'resumo', label: 'Resumo' },
    { id: 'contas', label: 'Contas' },
    { id: 'pessoas', label: 'Pessoas' },
    { id: 'historico', label: 'Histórico' },
  ],
  ongoing: [
    { id: 'resumo', label: 'Resumo' },
    { id: 'contas', label: 'Despesas' },
    { id: 'pessoas', label: 'Pessoas' },
    { id: 'historico', label: 'Histórico' },
  ],
}

export function GroupScreen({ id, tab: initialTab }: { id: string; tab: GroupTab }) {
  const [group, setGroup] = useState<Group | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [tab, setTab] = useState<GroupTab>(initialTab)
  const tabsId = useId()

  useEffect(() => {
    let active = true
    groupsApi.get(id).then(
      (loaded) => active && setGroup(loaded),
      (failure: unknown) => active && setError(messageOf(failure)),
    )
    return () => {
      active = false
    }
  }, [id])

  // A aba vai para o endereço sem navegar: navegar levaria o foco para o título, e quem
  // troca de aba pelo teclado precisa continuar nas abas
  function changeTab(next: GroupTab) {
    setTab(next)
    window.history.replaceState(window.history.state, '', groupPath(id, next))
  }

  if (error) {
    return (
      <Screen
        header={<BackHeader title="Racha" backTo="/" />}
        footer={<Button onClick={() => navigate('/')}>Voltar ao início</Button>}
      >
        <Heading>Não deu pra abrir o racha</Heading>
        <HelpText>{error}</HelpText>
      </Screen>
    )
  }
  if (!group) return null

  const header = (
    <div className="flex flex-col gap-2.5">
      <div className="flex min-h-11 items-center gap-3">
        <IconButton label="Voltar para o início" onClick={() => navigate('/')}>
          <ChevronLeftIcon />
        </IconButton>
        <Tag kind={group.kind} />
      </div>
      <div className="flex flex-col gap-0.5">
        <Heading>{group.name}</Heading>
        <HelpText>
          {dayLabel(group.createdAt)} · {group.members.length} pessoas
        </HelpText>
      </div>
      <Tabs items={TABS[group.kind]} value={tab} onChange={changeTab} label="Partes do racha" idPrefix={tabsId} />
    </div>
  )

  return (
    <Screen header={header}>
      <TabPanel idPrefix={tabsId} tab={tab} className="flex flex-col gap-3.5">
        {tab === 'resumo' && <SummaryTab kind={group.kind} />}
        {tab === 'contas' && <HelpText>{group.kind === 'quick' ? 'Nenhuma conta ainda.' : 'Nenhuma despesa ainda.'}</HelpText>}
        {tab === 'pessoas' && <PeopleTab group={group} onChange={setGroup} />}
        {tab === 'historico' && <HistoryTab group={group} />}
      </TabPanel>
    </Screen>
  )
}

// Os botões de lançar contas chegam com as despesas (M3): até lá, o resumo só explica
function SummaryTab({ kind }: { kind: GroupKind }) {
  return (
    <EmptyState title={kind === 'quick' ? 'Nenhuma conta ainda.' : 'Nenhuma despesa ainda.'}>
      <HelpText>
        {kind === 'quick'
          ? 'Quando o racha tiver contas, quem deve quanto aparece aqui.'
          : 'Quando o racha tiver despesas, o saldo de cada pessoa aparece aqui.'}
      </HelpText>
    </EmptyState>
  )
}

// Você primeiro; depois, em ordem alfabética
function sortedMembers(group: Group): Member[] {
  return [...group.members].sort((a, b) =>
    a.id === group.you ? -1 : b.id === group.you ? 1 : a.name.localeCompare(b.name, 'pt-BR'),
  )
}

function PeopleTab({ group, onChange }: { group: Group; onChange: (group: Group) => void }) {
  function replace(member: Member) {
    onChange({ ...group, members: group.members.map((m) => (m.id === member.id ? member : m)) })
  }

  return (
    <>
      <Card className="px-3.5 py-0.5">
        <Heading level={2} className="py-2.5">
          Quem tá no racha
        </Heading>
        <ul className="m-0 list-none p-0">
          {sortedMembers(group).map((member) => (
            <MemberRow key={member.id} group={group} member={member} onRenamed={replace} />
          ))}
        </ul>
      </Card>
      <InviteCard group={group} />
      <AddPersonCard group={group} onAdded={(member) => onChange({ ...group, members: [...group.members, member] })} />
    </>
  )
}

// Convidar pelo link (aba Pessoas, tela 28 do protótipo). Qualquer pessoa copia; só admin gera um
// link novo, que faz o antigo parar de funcionar
function InviteCard({ group }: { group: Group }) {
  const isAdmin = group.members.some((m) => m.id === group.you && m.isAdmin)
  const [url, setUrl] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)
  const [status, setStatus] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    groupsApi.invite(group.id).then(
      (invite) => active && setUrl(invite.url),
      (failure: unknown) => active && setError(messageOf(failure)),
    )
    return () => {
      active = false
    }
  }, [group.id])

  async function copy() {
    if (!url) return
    try {
      await navigator.clipboard.writeText(url)
      setCopied(true)
      setError(null)
    } catch {
      setError('Não deu pra copiar. Segure o link pra copiar à mão.')
    }
  }

  async function renew() {
    if (busy) return
    setBusy(true)
    setError(null)
    try {
      setUrl((await groupsApi.renewInvite(group.id)).url)
      setCopied(false)
      setStatus('Link novo gerado. O antigo parou de funcionar.')
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Card className="flex flex-col gap-2.5 p-3.5">
      <Heading level={2}>Convidar pelo link</Heading>
      <HelpText>Quem entrar pelo link escolhe o próprio nome na lista e passa a acompanhar o racha.</HelpText>
      {url && (
        <span className="rounded-sm border-2 border-dashed border-line-strong bg-background px-3 py-2.5 text-[15px] font-bold break-all">
          {url.replace(/^https?:\/\//, '')}
        </span>
      )}
      <div className="flex flex-wrap gap-2.5">
        <SmallButton onClick={copy} disabled={!url}>
          {copied ? 'Link copiado!' : 'Copiar link'}
        </SmallButton>
        {isAdmin && (
          <SmallButton onClick={renew} disabled={!url || busy}>
            Gerar link novo
          </SmallButton>
        )}
      </div>
      {isAdmin && <HelpText>Gerar um link novo faz o antigo parar de funcionar, caso ele tenha vazado.</HelpText>}
      {error && <ErrorText role="alert">{error}</ErrorText>}
      <p role="status" className="m-0 text-sm font-semibold empty:hidden">
        {status}
      </p>
    </Card>
  )
}

function MemberRow({ group, member, onRenamed }: { group: Group; member: Member; onRenamed: (member: Member) => void }) {
  const isYou = member.id === group.you
  // O nome de quem não tem conta, qualquer pessoa corrige; o de quem tem, só ela mesma
  const canRename = isYou || !member.hasAccount
  const id = useId()
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState(member.name)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const field = useRef<HTMLInputElement>(null)
  const editButton = useRef<HTMLButtonElement>(null)
  const wasEditing = useRef(false)

  // O foco vai para o campo ao abrir e volta para o botão ao fechar
  useEffect(() => {
    if (editing) field.current?.focus()
    else if (wasEditing.current) editButton.current?.focus()
    wasEditing.current = editing
  }, [editing])

  function open() {
    setName(member.name)
    setError(null)
    setEditing(true)
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    const clean = cleanName(name)
    if (!clean || busy) return
    if (clean === member.name) {
      setEditing(false)
      return
    }
    if (group.members.some((m) => m.id !== member.id && nameKey(m.name) === nameKey(clean))) {
      setError(duplicateMessage(clean))
      return
    }
    setBusy(true)
    setError(null)
    try {
      onRenamed(await groupsApi.renameMember(group.id, member.id, clean))
      setEditing(false)
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setBusy(false)
    }
  }

  return (
    <li className="flex min-h-14 flex-col justify-center gap-1 border-t-2 border-dashed border-line py-2 first:border-t-0">
      {editing ? (
        <form onSubmit={save} className="flex flex-col gap-2 py-1" noValidate>
          <Label htmlFor={`${id}-nome`}>{isYou ? 'O seu nome no racha' : `O nome de ${member.name}`}</Label>
          <TextField
            ref={field}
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
          <div className="flex items-center gap-4">
            <SmallButton type="submit" disabled={busy || !cleanName(name)}>
              Salvar
            </SmallButton>
            <LinkButton size="sm" onClick={() => setEditing(false)}>
              Cancelar
            </LinkButton>
          </div>
        </form>
      ) : (
        <div className="flex items-center gap-2">
          <span className="flex flex-grow flex-col items-start gap-1">
            <span className="text-base font-bold">{member.name}</span>
            <span className="flex flex-wrap gap-1.5">
              {member.isAdmin && <Badge variant="blue">admin</Badge>}
              <Badge>{isYou ? 'você' : member.hasAccount ? 'tem conta' : 'sem conta'}</Badge>
            </span>
          </span>
          {/* Um lápis discreto em vez de um link por pessoa (escolha de 20/11/2026: lista mais limpa) */}
          {canRename && (
            <GhostIconButton
              ref={editButton}
              label={isYou ? 'Mudar o seu nome no racha' : `Corrigir o nome de ${member.name}`}
              onClick={open}
            >
              <PencilIcon size={18} />
            </GhostIconButton>
          )}
        </div>
      )}
    </li>
  )
}

// Alguém que chegou depois: entra só com o nome, como na criação do racha
function AddPersonCard({ group, onAdded }: { group: Group; onAdded: (member: Member) => void }) {
  const id = useId()
  const [name, setName] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const full = group.members.length >= MAX_PEOPLE

  async function add(event: FormEvent) {
    event.preventDefault()
    const clean = cleanName(name)
    if (!clean || busy || full) return
    if (group.members.some((m) => nameKey(m.name) === nameKey(clean))) {
      setError(duplicateMessage(clean))
      return
    }
    setBusy(true)
    setError(null)
    try {
      onAdded(await groupsApi.addMember(group.id, clean))
      setName('')
    } catch (failure) {
      setError(messageOf(failure))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Card className="flex flex-col gap-2.5 p-3.5">
      <Heading level={2}>
        <label htmlFor={`${id}-nome`}>Chegou mais alguém?</label>
      </Heading>
      <form onSubmit={add} className="flex gap-2.5" noValidate>
        <TextField
          id={`${id}-nome`}
          size="sm"
          className="min-w-0 flex-1"
          placeholder="Nome"
          autoComplete="off"
          maxLength={NAME_MAX_LENGTH}
          disabled={full}
          value={name}
          onChange={(event) => setName(event.target.value)}
          aria-invalid={error !== null}
          aria-describedby={error ? `${id}-erro` : undefined}
        />
        <AddButton disabled={busy || full} />
      </form>
      {error && (
        <ErrorText id={`${id}-erro`} role="alert">
          {error}
        </ErrorText>
      )}
      <HelpText>
        {full ? `O racha já tem ${MAX_PEOPLE} pessoas, o máximo.` : 'Entra só com o nome, como na criação do racha.'}
      </HelpText>
    </Card>
  )
}

function HistoryTab({ group }: { group: Group }) {
  const [entries, setEntries] = useState<HistoryEntry[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    groupsApi.history(group.id).then(
      (loaded) => active && setEntries(loaded),
      (failure: unknown) => active && setError(messageOf(failure)),
    )
    return () => {
      active = false
    }
  }, [group.id])

  const lines = (entries ?? []).flatMap((entry) => {
    const text = describeEvent(entry, group)
    return text ? [{ id: entry.id, day: dayLabel(entry.at), text }] : []
  })

  return (
    <>
      <HelpText>Toda mudança fica registrada aqui, e todo mundo do racha vê.</HelpText>
      {error && <ErrorText role="alert">{error}</ErrorText>}
      {lines.length > 0 && (
        <Card className="px-3.5">
          <ul className="m-0 list-none p-0">
            {lines.map((line) => (
              <li
                key={line.id}
                className="flex min-h-[52px] items-start gap-2 border-t-2 border-dashed border-line py-2.5 first:border-t-0"
              >
                <span className="w-10 shrink-0 pt-0.5 text-xs font-bold text-ink-2">{line.day}</span>
                <span className="text-sm leading-[1.4]">{line.text}</span>
              </li>
            ))}
          </ul>
        </Card>
      )}
    </>
  )
}
