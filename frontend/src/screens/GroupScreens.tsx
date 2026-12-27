import { useCallback, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { NAME_MAX_LENGTH } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import { expensesApi, type ExpenseSummary } from '../api/expenses.ts'
import {
  cleanName,
  duplicateNameMessage,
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
import { settlementApi, type Settlement } from '../api/settlement.ts'
import { TAB_REFRESH_MS, tabApi, type Tab } from '../api/tab.ts'
import { linksApi, type GroupLink } from '../api/links.ts'
import { shareMessage, whatsappUrl } from '../groups/zap.ts'
import {
  Badge,
  Button,
  Card,
  ChevronLeftIcon,
  ChevronRightIcon,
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
  SettingsIcon,
  SmallButton,
  StepProgress,
  TabPanel,
  Tabs,
  Tag,
  TextField,
  Toast,
  type TabItem,
} from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { noticeOf, type ExpenseNotice } from '../expenses/notice.ts'
import { dayLabel, describeEvent } from '../groups/history.ts'
import { inlineName, sortedMembers } from '../groups/members.ts'
import { dateLabel, formatMoney } from '../money.ts'
import { navigate, noticeFrom } from '../router/router.ts'
import { expensePath, groupPath, newExpensePath, orderPath, payPath, personPath, settingsPath, tabClosePath, type GroupTab } from '../routes.ts'
import { useSession } from '../session/context.ts'
import { BeerArt, EmptyBeerArt, SuitcaseArt } from './Art.tsx'
import { BackHeader, HomeHeader, Screen, ScreenLoading } from './Screen.tsx'
import { SettlementSummary } from './SettlementParts.tsx'
import { TabCard, TabSummaryCard } from './TabScreens.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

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
const START: Record<GroupKind, { title: string; hint: string; path: string; className: string; Drawing: typeof BeerArt }> = {
  quick: {
    Drawing: BeerArt,
    title: 'Racha rápido',
    hint: 'A conta na hora',
    path: '/novo/rapido',
    className: 'bg-mustard text-on-mustard shadow-button-primary',
  },
  ongoing: {
    Drawing: SuitcaseArt,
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
        'relative flex h-[108px] cursor-pointer flex-col items-start justify-between rounded-sm border-2 border-border p-3 text-left text-[17px] font-bold',
        start.className,
      )}
    >
      <span>{start.title}</span>
      <span className="max-w-[calc(100%-50px)] text-[13px] leading-tight font-medium">{start.hint}</span>
      <start.Drawing className="start-art" />
    </button>
  )
}

// O seu saldo no racha, como no protótipo: recebe, deve, tudo certo ou sem contas ainda
function BalanceChip({ group }: { group: GroupSummary }) {
  if (group.yourBalance > 0) {
    return (
      <Chip variant="paid" size="lg">
        Você recebe {formatMoney(group.yourBalance)}
      </Chip>
    )
  }
  if (group.yourBalance < 0) {
    return (
      <Chip variant="owing" size="lg">
        Você deve {formatMoney(-group.yourBalance)}
      </Chip>
    )
  }
  if (group.openTab != null) {
    return (
      <Chip variant="neutral" size="lg">
        Comanda aberta: {formatMoney(group.openTab)}
      </Chip>
    )
  }
  return (
    <Chip variant="neutral" size="lg">
      {group.expenses > 0 ? 'Tudo certo' : 'Sem contas ainda'}
    </Chip>
  )
}

function expenseCount(kind: GroupKind, count: number): string {
  const word = kind === 'quick' ? (count === 1 ? 'conta' : 'contas') : count === 1 ? 'despesa' : 'despesas'
  return `${count} ${word}`
}

function GroupCard({ group }: { group: GroupSummary }) {
  return (
    <ListCard onClick={() => navigate(groupPath(group.id))}>
      <span className="flex w-full items-center gap-2">
        <span className="flex-grow text-base font-bold">{group.name}</span>
        <Tag kind={group.kind} />
      </span>
      <span className="text-[13px] text-ink-2">
        {group.people} pessoas · {expenseCount(group.kind, group.expenses)}
      </span>
      {group.status === 'open' ? (
        <BalanceChip group={group} />
      ) : group.status === 'settled' ? (
        <Chip variant="paid" size="lg">
          tudo pago
        </Chip>
      ) : (
        <Chip variant="owing" size="lg">
          encerrado com pendência
        </Chip>
      )}
    </ListCard>
  )
}

// A lista do início e a dos encerrados vêm da mesma rota
function useGroupList() {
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

  return { groups, error, retry }
}

function GroupList({ groups }: { groups: GroupSummary[] }) {
  return (
    <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
      {groups.map((group) => (
        <li key={group.id}>
          <GroupCard group={group} />
        </li>
      ))}
    </ul>
  )
}

export function HomeScreen() {
  const [notice, setNotice] = useState(() => noticeFrom(window.history.state))
  const { groups, error, retry } = useGroupList()

  // O aviso aparece uma vez: voltar ao início depois não mostra de novo
  useEffect(() => {
    if (noticeFrom(window.history.state)) window.history.replaceState(null, '', window.location.pathname)
  }, [])

  // Os rachas encerrados (tudo pago, ou encerrados com pendência) ficam fora da lista
  const open = groups?.filter((g) => g.status === 'open') ?? []
  const closed = groups?.filter((g) => g.status !== 'open') ?? []

  return (
    <Screen
      art="quick"
      header={
        <>
          <HomeHeader />
          <Heading className="beside-art">E aí, quem vai rachar hoje?</Heading>
        </>
      }
    >
      {notice && (
        <Toast actionLabel="Ok" onAction={() => setNotice(null)}>
          {notice}
        </Toast>
      )}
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
      ) : groups === null ? null : (
        <>
          {open.length === 0 ? (
            <EmptyState title="Nenhum racha aberto." art={<EmptyBeerArt />}>
              <HelpText>Bora começar um?</HelpText>
            </EmptyState>
          ) : (
            <GroupList groups={open} />
          )}
          {closed.length > 0 && (
            <LinkButton size="sm" className="self-start" onClick={() => navigate('/encerrados')}>
              Ver rachas encerrados ({closed.length})
            </LinkButton>
          )}
        </>
      )}
    </Screen>
  )
}

// Os rachas encerrados (tela do protótipo): tudo pago, ou encerrados com pendência
export function ClosedGroupsScreen() {
  const { groups, error, retry } = useGroupList()
  const closed = groups?.filter((g) => g.status !== 'open') ?? []
  return (
    <Screen art="empty" header={<BackHeader title="Rachas encerrados" backTo="/" />}>
      <Heading>Encerrados</Heading>
      {error ? (
        <>
          <ErrorText role="alert">{error}</ErrorText>
          <LinkButton size="sm" className="self-start" onClick={retry}>
            Tentar de novo
          </LinkButton>
        </>
      ) : groups === null ? null : closed.length === 0 ? (
        <HelpText>Nenhum racha encerrado ainda.</HelpText>
      ) : (
        <GroupList groups={closed} />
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
      <StepProgress current={step} total={2} className="beside-art" />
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
          art={kind}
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
      art={kind}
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

// As contas, o acerto e a comanda de um racha, carregados juntos; reload busca de novo (depois
// de desfazer, e a cada 15 segundos no Racha rápido)
function useExpenses(id: string) {
  const [data, setData] = useState<{ expenses: ExpenseSummary[]; settlement: Settlement; tab: Tab; link: GroupLink | null } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    let active = true
    // O link de consulta é só para o "Mandar no zap": sem ele, o resto da tela continua
    const link = linksApi.get(id).catch(() => null)
    Promise.all([expensesApi.list(id), settlementApi.get(id), tabApi.get(id), link]).then(
      ([expenses, settlement, tab, link]) => {
        if (!active) return
        setData({ expenses, settlement, tab, link })
        setError(null)
      },
      (failure: unknown) => active && setError(messageOf(failure)),
    )
    return () => {
      active = false
    }
  }, [id, attempt])

  const reload = useCallback(() => setAttempt((n) => n + 1), [])
  return { data, error, reload }
}

// A comanda se atualiza sozinha a cada 15 segundos com a tela aberta, e na hora em que a pessoa
// volta para o app (escolha de 03/12/2026). Com a tela escondida, não busca nada.
function useTabRefresh(active: boolean, reload: () => void) {
  useEffect(() => {
    if (!active) return
    const visible = () => document.visibilityState === 'visible'
    const timer = window.setInterval(() => visible() && reload(), TAB_REFRESH_MS)
    const onShow = () => visible() && reload()
    document.addEventListener('visibilitychange', onShow)
    return () => {
      window.clearInterval(timer)
      document.removeEventListener('visibilitychange', onShow)
    }
  }, [active, reload])
}

const LAUNCH: Record<GroupKind, { first: string; other: string }> = {
  quick: { first: 'Lançar a conta', other: 'Lançar outra conta' },
  ongoing: { first: 'Lançar a primeira despesa', other: 'Lançar outra despesa' },
}

export function GroupScreen({ id, tab: initialTab }: { id: string; tab: GroupTab }) {
  const [group, setGroup] = useState<Group | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [tab, setTab] = useState<GroupTab>(initialTab)
  const tabsId = useId()
  const expenses = useExpenses(id)
  useTabRefresh(group?.kind === 'quick' && (tab === 'resumo' || tab === 'contas'), expenses.reload)
  // O aviso que a conta nova (ou a edição, ou o apagar) deixou, com o "Desfazer"
  const [notice, setNotice] = useState<ExpenseNotice | null>(() => noticeOf(window.history.state))
  const [undoing, setUndoing] = useState(false)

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

  // O aviso aparece uma vez: voltar a esta tela depois não mostra de novo. Ele fica até a pessoa
  // sair da tela (sem sumir sozinho, para dar tempo de ler e de desfazer)
  useEffect(() => {
    if (noticeOf(window.history.state)) window.history.replaceState(null, '', window.location.pathname)
  }, [])

  async function undo() {
    if (!notice?.undo || undoing) return
    setUndoing(true)
    try {
      const undo = notice.undo
      if ('paymentId' in undo) await settlementApi.undo(id, undo.paymentId)
      else if ('orderId' in undo) await tabApi.undo(id, undo.orderId, undo.version)
      else await expensesApi.undo(id, undo.expenseId, undo.version)
      setNotice({ text: 'Pronto, desfeito.' })
      expenses.reload()
    } catch (failure) {
      setNotice({ text: messageOf(failure) })
    } finally {
      setUndoing(false)
    }
  }

  // A aba vai para o endereço sem navegar: navegar levaria o foco para o título, e quem
  // troca de aba pelo teclado precisa continuar nas abas
  function changeTab(next: GroupTab) {
    setTab(next)
    window.history.replaceState(window.history.state, '', groupPath(id, next))
  }

  if (error) {
    return (
      <Screen
        art="empty"
        header={<BackHeader title="Racha" backTo="/" />}
        footer={<Button onClick={() => navigate('/')}>Voltar ao início</Button>}
      >
        <Heading>Não deu pra abrir o racha</Heading>
        <HelpText>{error}</HelpText>
      </Screen>
    )
  }
  if (!group) return <ScreenLoading />

  const header = (
    <>
      <div className="flex min-h-11 items-center gap-3">
        <IconButton label="Voltar para o início" onClick={() => navigate('/')}>
          <ChevronLeftIcon />
        </IconButton>
        <Tag kind={group.kind} />
        <span className="flex-grow" />
        <IconButton label="Configurações do racha" onClick={() => navigate(settingsPath(group.id))}>
          <SettingsIcon />
        </IconButton>
      </div>
      <div className="beside-art flex flex-col gap-0.5">
        <Heading>{group.name}</Heading>
        <HelpText>
          {dayLabel(group.createdAt)} · {group.members.length} pessoas
        </HelpText>
      </div>
    </>
  )
  const tabs = <Tabs items={TABS[group.kind]} value={tab} onChange={changeTab} label="Partes do racha" idPrefix={tabsId} />

  // O rodapé do resumo e da lista de contas (como no protótipo). No Racha rápido: com a comanda
  // aberta, anotar é a ação da noite e fechar a conta fica logo abaixo; sem nada lançado, anotar
  // ou lançar a conta; com contas, o "Anotar pedidos" fica sempre logo abaixo (escolha de
  // 03/12/2026). Com tudo pago, o resumo leva de volta ao início.
  const count = expenses.data?.expenses.length ?? 0
  const orders = expenses.data?.tab.orders.length ?? 0
  const quick = group.kind === 'quick'
  const launch = () => navigate(newExpensePath(group.id))
  const annotate = () => navigate(orderPath(group.id))
  const closeTab = () => navigate(tabClosePath(group.id))
  const launchText = count === 0 ? LAUNCH[group.kind].first : LAUNCH[group.kind].other
  const allPaid = count > 0 && expenses.data?.settlement.debts.length === 0
  const link = (text: string, action: () => void) => (
    <LinkButton key={text} className="self-center" onClick={action}>
      {text}
    </LinkButton>
  )
  let footer: ReactNode = undefined
  if (expenses.data && (tab === 'resumo' || tab === 'contas')) {
    if (quick && orders > 0) {
      footer =
        tab === 'resumo' ? (
          <>
            <Button onClick={annotate}>Anotar pedido</Button>
            {link('Fechar a conta', closeTab)}
          </>
        ) : (
          <Button onClick={closeTab}>Fechar a conta</Button>
        )
    } else if (quick && count === 0 && tab === 'resumo') {
      footer = (
        <>
          <Button onClick={annotate}>Anotar o primeiro pedido</Button>
          {link('Já tenho a conta: lançar', launch)}
        </>
      )
    } else if (tab === 'resumo' && allPaid) {
      footer = (
        <>
          <Button onClick={() => navigate('/')}>Voltar ao início</Button>
          {link(launchText, launch)}
          {quick && link('Anotar pedidos', annotate)}
        </>
      )
    } else if (tab === 'resumo' && count > 0) {
      // Com dívidas (M5, protótipo): quem deve paga; quem recebe manda o link de consulta no zap
      const mine = expenses.data.settlement.debts.find((d) => d.from === group.you)
      const shared = expenses.data.link
      const linkWorks = shared !== null && shared.enabled && !shared.expired
      const share = () =>
        linkWorks && window.open(whatsappUrl(shareMessage(group.name, group.kind, shared.url, false)), '_blank', 'noopener,noreferrer')
      footer = (
        <>
          {mine ? (
            <Button onClick={() => navigate(payPath(group.id, mine.from, mine.to))}>Pagar minha parte</Button>
          ) : (
            <>
              <Button onClick={share} disabled={!linkWorks}>
                Mandar no zap
              </Button>
              {!linkWorks && shared && <HelpText className="text-center">O link de consulta está desligado. Dá pra ligar na engrenagem.</HelpText>}
            </>
          )}
          {mine && linkWorks && link('Mandar no zap', share)}
          {link(launchText, launch)}
          {quick && link('Anotar pedidos', annotate)}
        </>
      )
    } else {
      footer = <Button onClick={launch}>{launchText}</Button>
    }
  }

  return (
    <Screen art={group.kind} header={header} tabs={tabs} footer={footer}>
      {notice && (
        <Toast actionLabel={notice.undo ? 'Desfazer' : 'Ok'} onAction={notice.undo ? undo : () => setNotice(null)}>
          {notice.text}
        </Toast>
      )}
      <TabPanel idPrefix={tabsId} tab={tab} className="flex flex-col gap-3.5">
        {(tab === 'resumo' || tab === 'contas') && expenses.error && (
          <>
            <ErrorText role="alert">{expenses.error}</ErrorText>
            <LinkButton size="sm" className="self-start" onClick={expenses.reload}>
              Tentar de novo
            </LinkButton>
          </>
        )}
        {tab === 'resumo' && expenses.data && (
          <SummaryTab group={group} settlement={expenses.data.settlement} tab={expenses.data.tab} count={count} />
        )}
        {tab === 'contas' && expenses.data && (
          <ExpensesTab group={group} expenses={expenses.data.expenses} tab={expenses.data.tab} onOpenTab={() => changeTab('resumo')} />
        )}
        {tab === 'pessoas' && <PeopleTab group={group} onChange={setGroup} />}
        {tab === 'historico' && <HistoryTab group={group} />}
      </TabPanel>
    </Screen>
  )
}

const EMPTY: Record<GroupKind, { title: string; text: string; art: ReactNode }> = {
  quick: {
    art: <EmptyBeerArt />,
    title: 'Nenhuma conta ainda.',
    text: 'Ainda no bar? Anote cada pedido quando chegar e feche a conta no fim. Já tem a conta na mão? Lance direto.',
  },
  ongoing: {
    art: <SuitcaseArt />,
    title: 'Nenhuma despesa ainda.',
    text: 'Lança aqui cada gasto do grupo: a pousada, o mercado, a gasolina.',
  },
}

// O resumo: o destaque, quem tá devendo e quem já pagou (o acerto, M4)
// Com a comanda aberta, ela vem no topo (protótipo)
function SummaryTab({ group, settlement, tab, count }: { group: Group; settlement: Settlement; tab: Tab; count: number }) {
  const openTab = tab.orders.length > 0
  if (count === 0) {
    return openTab ? (
      <TabCard group={group} tab={tab} />
    ) : (
      <EmptyState title={EMPTY[group.kind].title} art={EMPTY[group.kind].art}>
        <HelpText>{EMPTY[group.kind].text}</HelpText>
      </EmptyState>
    )
  }
  return (
    <>
      {openTab && <TabCard group={group} tab={tab} />}
      <SettlementSummary group={group} settlement={settlement} openTab={openTab} />
    </>
  )
}

// "pago por você", "pago por mais de uma pessoa" ou "cada um pagou no caixa"
function paidByLine(group: Group, expense: ExpenseSummary): string {
  if (expense.paymentMethod === 'each') return 'cada um pagou no caixa'
  if (expense.paidBy.length > 1) return 'pago por mais de uma pessoa'
  return `pago por ${inlineName(group, expense.paidBy[0] ?? null)}`
}

// A lista de contas, da mais recente para a mais antiga; cada uma abre a tela dela
function ExpensesTab({
  group,
  expenses,
  tab,
  onOpenTab,
}: {
  group: Group
  expenses: ExpenseSummary[]
  tab: Tab
  onOpenTab: () => void
}) {
  if (tab.orders.length > 0) {
    return (
      <>
        <TabSummaryCard tab={tab} onOpen={onOpenTab} />
        {expenses.length > 0 && <ExpensesTab group={group} expenses={expenses} tab={{ orders: [], total: 0 }} onOpenTab={onOpenTab} />}
      </>
    )
  }
  if (expenses.length === 0) {
    return (
      <EmptyState title={EMPTY[group.kind].title} art={EMPTY[group.kind].art}>
        <HelpText>{EMPTY[group.kind].text}</HelpText>
      </EmptyState>
    )
  }
  return (
    <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
      {expenses.map((expense) => (
        <li key={expense.id}>
          <ListCard onClick={() => navigate(expensePath(group.id, expense.id))}>
            <span className="flex w-full items-baseline gap-2">
              <span className="flex-grow text-base font-bold">{expense.description}</span>
              <span className="text-base font-bold tabular-nums">{formatMoney(expense.total)}</span>
            </span>
            <span className="text-[13px] text-ink-2">
              {paidByLine(group, expense)}
              {expense.createdById ? ` · lançada por ${inlineName(group, expense.createdById)}` : ''} · {dateLabel(expense.date)}
            </span>
          </ListCard>
        </li>
      ))}
    </ul>
  )
}

function PeopleTab({ group, onChange }: { group: Group; onChange: (group: Group) => void }) {
  return (
    <>
      <Card className="px-3.5 py-0.5">
        <Heading level={2} className="py-2.5">
          Quem tá no racha
        </Heading>
        <ul className="m-0 list-none p-0">
          {sortedMembers(group).map((member) => (
            <PersonRow key={member.id} group={group} member={member} />
          ))}
        </ul>
      </Card>
      <InviteCard group={group} />
      <AddPersonCard group={group} onAdded={(member) => onChange({ ...group, members: [...group.members, member] })} />
    </>
  )
}

// Cada pessoa abre a tela dela, com o que dá para fazer ali (escolha de 20/11/2026: a lista
// fica limpa, e a mesma tela recebe a chave Pix de cada pessoa no M5)
function PersonRow({ group, member }: { group: Group; member: Member }) {
  const isYou = member.id === group.you
  return (
    <li className="border-t-2 border-dashed border-line first:border-t-0">
      <button
        type="button"
        onClick={() => navigate(personPath(group.id, member.id))}
        className="flex min-h-14 w-full cursor-pointer items-center gap-2 border-0 bg-transparent py-2 text-left text-ink"
      >
        <span className="flex flex-grow flex-col items-start gap-1">
          <span className="text-base font-bold">{member.name}</span>
          <span className="flex flex-wrap gap-1.5">
            {member.isAdmin && <Badge variant="blue">admin</Badge>}
            <Badge>{isYou ? 'você' : member.hasAccount ? 'tem conta' : 'sem conta'}</Badge>
          </span>
        </span>
        <ChevronRightIcon size={18} className="shrink-0 text-ink-2" />
      </button>
    </li>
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
      setError(duplicateNameMessage(clean))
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
