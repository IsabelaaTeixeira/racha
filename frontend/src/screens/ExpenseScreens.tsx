import { useEffect, useId, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { ApiError } from '../api/client.ts'
import {
  DESCRIPTION_MAX_LENGTH,
  expensesApi,
  type Expense,
  type ExpenseRequest,
  type PaymentInput,
  type Preview,
  type Share,
  type SplitInput,
} from '../api/expenses.ts'
import type { Group, GroupKind } from '../api/groups.ts'
import { tabApi, type Tab } from '../api/tab.ts'
import {
  Block,
  Button,
  Card,
  CheckCard,
  ChevronLeftIcon,
  CloseIcon,
  ConfirmBox,
  ErrorText,
  GhostIconButton,
  Heading,
  HelpText,
  IconButton,
  Label,
  LinkButton,
  MoneyField,
  OptionCard,
  Pill,
  Row,
  SmallButton,
  StepProgress,
  Switch,
  TextField,
  Toast,
} from '../components/ui/index.ts'
import {
  consumptionPreview,
  draftFrom,
  draftFromTab,
  emptyItem,
  emptyOwnItem,
  feeOf,
  isBlank,
  INVALID_MONEY,
  itemsCheck,
  MAX_PARTS,
  METHODS,
  mixedCheck,
  newDraft,
  partsOf,
  prefill,
  requestOf,
  splitHint,
  subtotalOf,
  sumMoney,
  sumPercent,
  totalOf,
  type Draft,
  type DraftMethod,
  type ItemRow,
  type OwnRow,
} from '../expenses/draft.ts'
import { noticeOf, noticeState, type ExpenseNotice } from '../expenses/notice.ts'
import { displayName, inlineName, sortedMembers } from '../groups/members.ts'
import { leftText } from '../groups/tab.ts'
import { useGroup } from '../groups/useGroup.ts'
import {
  dateLabel,
  formatMoney,
  formatPercent,
  localToday,
  MAX_SERVICE_FEE,
  MAX_SUBTOTAL,
  parseMoney,
  parsePercent,
  serviceFee,
  sharedItemText,
} from '../money.ts'
import { navigate, useLocation } from '../router/router.ts'
import { expensePath, groupPath, newExpensePath, tabClosePath } from '../routes.ts'
import { BackHeader, Screen, ScreenLoading } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// As palavras de cada tipo de racha: no rápido é "conta"; no fixo, "despesa"
const WORDS: Record<
  GroupKind,
  { one: string; title: string; newTitle: string; editTitle: string; save: string; subtotal: string; question: string; valueHelp: string; confirm: string }
> = {
  quick: {
    one: 'conta',
    title: 'Conta',
    newTitle: 'Nova conta',
    editTitle: 'Editar conta',
    save: 'Salvar conta',
    subtotal: 'Comanda',
    question: 'Quanto deu a comanda?',
    valueHelp: 'Sem a taxa de serviço: ela vem logo abaixo.',
    confirm: 'Confere a conta',
  },
  ongoing: {
    one: 'despesa',
    title: 'Despesa',
    newTitle: 'Nova despesa',
    editTitle: 'Editar despesa',
    save: 'Salvar despesa',
    subtotal: 'Valor',
    question: 'Quanto foi a despesa?',
    valueHelp: 'Sem a taxa de serviço. Se teve, ligue logo abaixo.',
    confirm: 'Confere a despesa',
  },
}

function capitalized(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1)
}

// "Aline", "Aline e Bia", "Aline, Bia e Caio"
function joinNames(names: string[]): string {
  return names.length <= 1 ? names.join('') : `${names.slice(0, -1).join(', ')} e ${names[names.length - 1]}`
}

function extraCentsText(cents: number): string {
  return cents === 1 ? '1 centavo a mais' : `${cents} centavos a mais`
}

function paidByText(group: Group, payment: PaymentInput): string {
  if (payment.method === 'each') return 'cada um pagou a sua parte no caixa'
  if (payment.method === 'several') return 'pago por mais de uma pessoa'
  return `pago por ${inlineName(group, payment.payer ?? null)}`
}

// Quando o racha não abre (não existe, ou a pessoa não está mais nele)
function Unavailable({ message, backTo }: { message: string; backTo: string }) {
  return (
    <Screen
      art="empty"
      header={<BackHeader title="Racha" backTo={backTo} />}
      footer={<Button onClick={() => navigate(backTo)}>Voltar</Button>}
    >
      <Heading>Não deu pra abrir</Heading>
      <HelpText>{message}</HelpText>
    </Screen>
  )
}

// A conta nova (e a edição), em passos, como no protótipo: o valor e a taxa, quem pagou (e
// quanto, se foi mais de uma pessoa), como dividir, o detalhe da divisão e o resumo. Cada passo
// entra no histórico do navegador, então o voltar do celular volta um passo sem perder nada.
type Step = 'valor' | 'pagou' | 'pagadores' | 'dividir' | 'detalhe' | 'resumo'
const STEPS: readonly Step[] = ['valor', 'pagou', 'pagadores', 'dividir', 'detalhe', 'resumo']
const STEP_NUMBER: Record<Step, number> = { valor: 1, pagou: 2, pagadores: 2, dividir: 3, detalhe: 4, resumo: 4 }
const TOTAL_STEPS = 4

function stepOf(state: unknown): Step {
  if (state && typeof state === 'object' && 'step' in state && STEPS.includes(state.step as Step)) return state.step as Step
  return 'valor'
}

type Flow = {
  group: Group
  draft: Draft
  update: (patch: Partial<Draft>) => void
  replace: (draft: Draft) => void
  go: (step: Step) => void
  header: ReactNode
  launcherId: string | null
  editing: Expense | null
  // Fechando a conta da comanda: os pedidos que viraram os itens
  closing: Tab | null
}

// fromTab: fechar a conta da comanda (o fluxo de lançar, já preenchido com os pedidos)
export function ExpenseFlowScreen({ id, expenseId, fromTab = false }: { id: string; expenseId?: string; fromTab?: boolean }) {
  const { group, error: groupError } = useGroup(id)
  const step = stepOf(useLocation().state)
  const path = expenseId ? expensePath(id, expenseId, true) : fromTab ? tabClosePath(id) : newExpensePath(id)
  const origin = expenseId ? expensePath(id, expenseId) : groupPath(id)
  const [expense, setExpense] = useState<Expense | null>(null)
  const [count, setCount] = useState<number | null>(null)
  const [tab, setTab] = useState<Tab | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [edits, setEdits] = useState<Draft | null>(null)

  useEffect(() => {
    let active = true
    const load = expenseId
      ? expensesApi.get(id, expenseId).then((loaded) => active && setExpense(loaded))
      : expensesApi.list(id).then((list) => active && setCount(list.length))
    load.catch((failure: unknown) => active && setLoadError(messageOf(failure)))
    if (fromTab) {
      tabApi.get(id).then(
        (loaded) => active && setTab(loaded),
        (failure: unknown) => active && setLoadError(messageOf(failure)),
      )
    }
    return () => {
      active = false
    }
  }, [id, expenseId, fromTab])

  // O rascunho começa da conta salva (editar), da comanda (fechar) ou do zero; depois, fica com o
  // que a pessoa mudou
  const initial = useMemo(() => {
    if (!group) return null
    if (expenseId) return expense ? draftFrom(expense, group) : null
    if (fromTab) return count === null || tab === null ? null : draftFromTab(newDraft(group, count), tab)
    return count === null ? null : newDraft(group, count)
  }, [group, expense, count, expenseId, fromTab, tab])
  const draft = edits ?? initial

  // O rascunho vive só na memória: aberto no meio do fluxo (a página recarregou), volta ao começo
  const checked = useRef(false)
  useEffect(() => {
    if (!draft || checked.current) return
    checked.current = true
    if (step !== 'valor') navigate(path, { replace: true })
  }, [draft, step, path])

  // Voltar pelo navegador troca o passo sem navegar: o foco vai para a pergunta nova
  const lastStep = useRef(step)
  useEffect(() => {
    if (lastStep.current === step) return
    lastStep.current = step
    const title = document.querySelector<HTMLElement>('h1')
    title?.setAttribute('tabindex', '-1')
    title?.focus({ preventScroll: true })
  }, [step])

  const error = groupError ?? loadError
  if (error) return <Unavailable message={error} backTo={expenseId ? groupPath(id, 'contas') : groupPath(id)} />
  if (!group || !draft) return <ScreenLoading />

  const words = WORDS[group.kind]
  const flow: Flow = {
    group,
    draft,
    update: (patch) => setEdits({ ...draft, ...patch }),
    replace: setEdits,
    go: (next) => navigate(path, { state: { step: next } }),
    header: (
      <FlowHeader
        title={expense ? words.editTitle : fromTab ? 'Fechar a conta' : words.newTitle}
        step={step}
        onBack={() => (step === 'valor' ? navigate(origin) : window.history.back())}
      />
    ),
    // Os centavos que sobram vão primeiro para quem lançou (ao editar, continua sendo quem lançou)
    launcherId: expense ? expense.createdById : group.you,
    editing: expense,
    closing: fromTab ? tab : null,
  }

  switch (step) {
    case 'valor':
      return <ValueStep flow={flow} />
    case 'pagou':
      return <PayerStep flow={flow} />
    case 'pagadores':
      return <PayersStep flow={flow} />
    case 'dividir':
      return <MethodStep flow={flow} />
    case 'detalhe':
      return <DetailStep flow={flow} />
    case 'resumo':
      return <SummaryStep flow={flow} />
  }
}

function FlowHeader({ title, step, onBack }: { title: string; step: Step; onBack: () => void }) {
  return (
    <div className="flex flex-col gap-3">
      <div className="flex min-h-11 items-center gap-3">
        <IconButton label="Voltar" onClick={onBack}>
          <ChevronLeftIcon />
        </IconButton>
        <span className="flex-grow text-[15px] font-semibold">{title}</span>
      </div>
      <StepProgress current={STEP_NUMBER[step]} total={TOTAL_STEPS} label={step === 'resumo' ? 'RESUMO' : undefined} className="beside-art" />
    </div>
  )
}

// Passo 1: o valor da conta, sem a taxa, e a taxa de serviço (no rápido, 10% ligada)
function ValueStep({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const id = useId()
  const words = WORDS[group.kind]
  const [touched, setTouched] = useState(false)
  const [changingFee, setChangingFee] = useState(false)
  const subtotal = subtotalOf(draft)
  const fee = feeOf(draft)
  // O rótulo mostra a porcentagem combinada mesmo com a taxa desligada, como no protótipo
  const configured = parsePercent(draft.fee)
  const feeLabel = configured !== null && configured <= MAX_SERVICE_FEE ? formatPercent(configured) : `${draft.fee.trim() || '0'}%`
  const typed = parseMoney(draft.subtotal)
  const valueError =
    typed !== null && typed > MAX_SUBTOTAL
      ? 'A conta pode ter até R$ 1.000.000,00.'
      : touched && subtotal === null
        ? 'Digite um valor maior que zero, como 196,00.'
        : null
  const valid = subtotal !== null && fee !== null

  function next(event: FormEvent) {
    event.preventDefault()
    if (valid) flow.go('pagou')
    else setTouched(true)
  }

  return (
    <form onSubmit={next} noValidate>
      <Screen
        header={flow.header}
        bodyClassName="pt-8"
        footer={
          <Button type="submit" disabled={!valid}>
            Continuar
          </Button>
        }
      >
        <h1 className="m-0">
          <Label variant="question" htmlFor={`${id}-valor`}>
            {flow.closing ? 'Quanto deu a conta do bar?' : words.question}
          </Label>
        </h1>
        <MoneyField
          id={`${id}-valor`}
          size="lg"
          placeholder="0,00"
          value={draft.subtotal}
          onChange={(event) => update({ subtotal: event.target.value })}
          onBlur={() => setTouched(true)}
          aria-invalid={valueError !== null}
          aria-describedby={`${id}-ajuda${valueError ? ` ${id}-erro` : ''}`}
        />
        {valueError && (
          <ErrorText id={`${id}-erro`} role="alert">
            {valueError}
          </ErrorText>
        )}
        <HelpText id={`${id}-ajuda`}>
          {flow.closing
            ? `A comanda soma ${formatMoney(flow.closing.total)}, sem a taxa. Se a conta do bar veio diferente, corrija aqui; o que faltar dá pra anotar nos itens.`
            : words.valueHelp}
        </HelpText>
        <Card className="px-3.5">
          <div className="flex min-h-14 items-center gap-2 py-2.5">
            <span className="flex min-w-0 flex-1 flex-col">
              <span className="flex flex-wrap items-baseline gap-x-1.5">
                <span id={`${id}-taxa`} className="text-[15px] font-semibold">
                  Taxa de serviço ({feeLabel})
                </span>
                {draft.feeOn && !changingFee && (
                  <LinkButton size="sm" aria-label="Mudar a porcentagem da taxa" onClick={() => setChangingFee(true)}>
                    Mudar
                  </LinkButton>
                )}
              </span>
              <span className="text-xs text-ink-2">Dividida na proporção do consumo</span>
            </span>
            <span className="text-[15px] font-semibold whitespace-nowrap tabular-nums">
              {formatMoney(serviceFee(subtotal ?? 0, fee ?? 0))}
            </span>
            <Switch checked={draft.feeOn} onChange={(on) => update({ feeOn: on })} labelledBy={`${id}-taxa`} />
          </div>
          {draft.feeOn && changingFee && (
            <div className="flex flex-col gap-1.5 pb-3">
              <div className="flex items-center gap-2">
                <Label htmlFor={`${id}-porcentagem`} className="flex-1">
                  Porcentagem da taxa
                </Label>
                {/* O campo ocupa a largura toda da caixa: a caixa é que tem o tamanho certo */}
                <div className="w-20 shrink-0">
                  <TextField
                    id={`${id}-porcentagem`}
                    size="sm"
                    inputMode="decimal"
                    autoComplete="off"
                    className="text-center"
                    value={draft.fee}
                    onChange={(event) => update({ fee: event.target.value })}
                    aria-invalid={fee === null}
                    aria-describedby={fee === null ? `${id}-erro-taxa` : undefined}
                  />
                </div>
                <span className="text-base font-semibold">%</span>
              </div>
              {fee === null && (
                <ErrorText id={`${id}-erro-taxa`} role="alert">
                  A taxa de serviço vai de 0% a 30%.
                </ErrorText>
              )}
            </div>
          )}
          <Row>
            <span className="flex-1 text-[15px] font-bold">Total</span>
            <span className="text-[15px] font-bold tabular-nums">{formatMoney(totalOf(draft))}</span>
          </Row>
        </Card>
      </Screen>
    </form>
  )
}

// Passo 2: quem pagou (uma pessoa, mais de uma ou, no rápido, cada um no caixa)
function PayerStep({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const name = useId()
  return (
    <Screen
      header={flow.header}
      footer={<Button onClick={() => flow.go(draft.payer === 'several' ? 'pagadores' : 'dividir')}>Continuar</Button>}
    >
      <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
        <legend className="mb-3 p-0">
          <Heading>Quem pagou?</Heading>
        </legend>
        {sortedMembers(group).map((member) => (
          <OptionCard
            key={member.id}
            name={name}
            value={member.id}
            checked={draft.payer === member.id}
            onChange={(payer) => update({ payer })}
          >
            {displayName(group, member.id)}
          </OptionCard>
        ))}
        <OptionCard
          name={name}
          value="several"
          checked={draft.payer === 'several'}
          onChange={(payer) => update({ payer })}
          description="Ex.: dividiram no cartão de dois."
        >
          Mais de uma pessoa
        </OptionCard>
        {group.kind === 'quick' && (
          <OptionCard
            name={name}
            value="each"
            checked={draft.payer === 'each'}
            onChange={(payer) => update({ payer })}
            description="Ninguém fica devendo nada."
          >
            Cada um pagou a sua parte no caixa
          </OptionCard>
        )}
      </fieldset>
    </Screen>
  )
}

// Uma linha de valor por pessoa (quanto pagou, quanto paga)
function MoneyRows({
  flow,
  values,
  onChange,
}: {
  flow: Flow
  values: Record<string, string>
  onChange: (memberId: string, value: string) => void
}) {
  const id = useId()
  return (
    <div className="flex flex-col gap-2.5">
      {sortedMembers(flow.group).map((member) => (
        <div key={member.id} className="flex items-center gap-3">
          <Label htmlFor={`${id}-${member.id}`} className="flex-1 text-base font-bold">
            {displayName(flow.group, member.id)}
          </Label>
          <MoneyField
            id={`${id}-${member.id}`}
            size="sm"
            className="w-40"
            placeholder="0,00"
            value={values[member.id] ?? ''}
            onChange={(event) => onChange(member.id, event.target.value)}
          />
        </div>
      ))}
    </div>
  )
}

// A soma do que foi digitado e, se não fecha, quanto falta ou passa (o erro aparece no passo
// em que nasce, como no protótipo)
function SumStatus({ text, error }: { text: string; error: string | null }) {
  return (
    <div aria-live="polite" className="flex flex-col gap-1">
      <p className="m-0 text-[15px] font-bold tabular-nums">{text}</p>
      {error && <ErrorText>{error}</ErrorText>}
    </div>
  )
}

// Passo 2b: quanto cada um pagou, quando foi mais de uma pessoa
function PayersStep({ flow }: { flow: Flow }) {
  const { draft, update } = flow
  const total = totalOf(draft)
  const { sum, invalid } = sumMoney(draft.paid)
  const difference = total - sum
  const error = invalid
    ? INVALID_MONEY
    : sum > 0 && difference !== 0
      ? difference > 0
        ? `Falta ${formatMoney(difference)} pra fechar o total.`
        : `Passou ${formatMoney(-difference)} do total.`
      : null
  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={invalid || sum === 0 || difference !== 0} onClick={() => flow.go('dividir')}>
          Continuar
        </Button>
      }
    >
      <Heading>Quanto cada um pagou?</Heading>
      <HelpText>
        A soma tem que dar {formatMoney(total)}
        {(feeOf(draft) ?? 0) > 0 ? ', com a taxa' : ''}. Quem não pagou nada fica em branco.
      </HelpText>
      <MoneyRows flow={flow} values={draft.paid} onChange={(memberId, value) => update({ paid: { ...draft.paid, [memberId]: value } })} />
      <SumStatus text={`Somando ${formatMoney(sum)} de ${formatMoney(total)}.`} error={error} />
    </Screen>
  )
}

// Passo 3: como dividir o valor da conta
function MethodStep({ flow }: { flow: Flow }) {
  const { group, draft } = flow
  const name = useId()
  return (
    <Screen header={flow.header} footer={<Button onClick={() => flow.go('detalhe')}>Continuar</Button>}>
      <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
        <legend className="mb-3 p-0">
          <Heading>Como dividir os {formatMoney(subtotalOf(draft) ?? 0)}?</Heading>
        </legend>
        {METHODS.map((method) => (
          <OptionCard
            key={method.id}
            name={name}
            value={method.id}
            checked={draft.method === method.id}
            onChange={(value) => flow.replace(prefill(draft, value as DraftMethod, group, flow.launcherId))}
            description={method.hint}
          >
            {method.title}
          </OptionCard>
        ))}
      </fieldset>
    </Screen>
  )
}

// Passo 4: o detalhe da forma escolhida
function DetailStep({ flow }: { flow: Flow }) {
  switch (flow.draft.method) {
    case 'equal':
      return <EqualDetail flow={flow} />
    case 'amounts':
      return <AmountsDetail flow={flow} />
    case 'percentages':
      return <PercentagesDetail flow={flow} />
    case 'shares':
      return <SharesDetail flow={flow} />
    case 'items':
      return <ItemsDetail flow={flow} />
    case 'mixed':
      return <MixedDetail flow={flow} />
  }
}

// Por igual: quem entra na divisão (todo mundo vem marcado; quem não entra, desmarca)
function EqualDetail({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const marked = draft.participants
  const inOrder = sortedMembers(group)
    .filter((m) => marked.includes(m.id))
    .map((m) => m.id)
  const hint = splitHint(subtotalOf(draft) ?? 0, inOrder, group, flow.launcherId, (id) => inlineName(group, id), 'Marque pelo menos uma pessoa.')

  function toggle(memberId: string, on: boolean) {
    update({ participants: on ? [...marked, memberId] : marked.filter((p) => p !== memberId) })
  }

  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={marked.length === 0} onClick={() => flow.go('resumo')}>
          Continuar
        </Button>
      }
    >
      <div className="flex flex-col gap-1.5">
        <Heading>Quem entra na divisão?</Heading>
        <HelpText aria-live="polite">{hint}</HelpText>
      </div>
      <div className="flex flex-col gap-2.5">
        {sortedMembers(group).map((member) => (
          <CheckCard key={member.id} checked={marked.includes(member.id)} onChange={(on) => toggle(member.id, on)}>
            {displayName(group, member.id)}
          </CheckCard>
        ))}
      </div>
    </Screen>
  )
}

// Os campos de um item: o nome, o valor e o botão de tirar (por itens e misto)
function ItemFields({
  row,
  nameLabel,
  valueLabel,
  removeLabel,
  onChange,
  onRemove,
}: {
  row: { description: string; value: string }
  nameLabel: string
  valueLabel: string
  removeLabel: string
  onChange: (patch: { description?: string; value?: string }) => void
  onRemove: () => void
}) {
  return (
    <div className="flex items-center gap-1.5">
      <TextField
        size="sm"
        className="h-11 min-w-0 flex-1 px-2.5 text-[15px]"
        placeholder="Item"
        autoComplete="off"
        maxLength={DESCRIPTION_MAX_LENGTH}
        aria-label={nameLabel}
        value={row.description}
        onChange={(event) => onChange({ description: event.target.value })}
      />
      <MoneyField
        size="sm"
        className="w-28 shrink-0 px-2"
        placeholder="0,00"
        aria-label={valueLabel}
        value={row.value}
        onChange={(event) => onChange({ value: event.target.value })}
      />
      <GhostIconButton label={removeLabel} onClick={onRemove}>
        <CloseIcon size={16} />
      </GhostIconButton>
    </div>
  )
}

// Por itens: a conta inteira anotada item por item, e cada item vai para quem consumiu (um item
// de várias pessoas é dividido por igual entre elas). A conta só fecha quando os itens somam o valor.
function ItemsDetail({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const { sum, error } = itemsCheck(draft)
  const people = sortedMembers(group)

  function change(key: string, patch: Partial<ItemRow>) {
    update({ items: draft.items.map((row) => (row.key === key ? { ...row, ...patch } : row)) })
  }

  function toggle(row: ItemRow, memberId: string) {
    const consumers = row.consumers.includes(memberId) ? row.consumers.filter((id) => id !== memberId) : [...row.consumers, memberId]
    change(row.key, { consumers })
  }

  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={error !== null} onClick={() => flow.go('resumo')}>
          Continuar
        </Button>
      }
    >
      <div className="flex flex-col gap-1.5">
        <Heading className="text-[26px]">O que veio na conta?</Heading>
        <HelpText>Anote cada item e toque em quem consumiu. Item de mais de uma pessoa é dividido entre elas.</HelpText>
      </div>
      {draft.items.map((row, index) => {
        const name = row.description.trim() || `item ${index + 1}`
        const cents = parseMoney(row.value) ?? 0
        const consumers = people.filter((m) => row.consumers.includes(m.id)).map((m) => m.id)
        return (
          <Block key={row.key} className="flex flex-col gap-2.5 py-3 pr-2.5 pl-3.5">
            <ItemFields
              row={row}
              nameLabel={`Nome do item ${index + 1}`}
              valueLabel={`Valor do item ${index + 1}`}
              removeLabel={`Tirar ${name}`}
              onChange={(patch) => change(row.key, patch)}
              onRemove={() => update({ items: draft.items.filter((other) => other.key !== row.key) })}
            />
            <div role="group" aria-label={`Quem consumiu ${name}`} className="flex flex-wrap gap-2">
              {people.map((member) => (
                <Pill key={member.id} className="px-3" pressed={row.consumers.includes(member.id)} onClick={() => toggle(row, member.id)}>
                  {displayName(group, member.id)}
                </Pill>
              ))}
            </div>
            <p className="m-0 text-[13px] text-ink-2 tabular-nums">
              {consumers.length === 0
                ? 'Toque em quem consumiu.'
                : consumers.length === 1
                  ? `Tudo pra ${inlineName(group, consumers[0])}.`
                  : sharedItemText(cents, consumers.length)}
            </p>
          </Block>
        )
      })}
      <SmallButton className="self-start" onClick={() => update({ items: [...draft.items, emptyItem()] })}>
        + Adicionar item
      </SmallButton>
      <SumStatus text={`Anotado: ${formatMoney(sum)} de ${formatMoney(subtotalOf(draft) ?? 0)}.`} error={error} />
    </Screen>
  )
}

// Misto: quem marca paga só o que consumiu (e anota os próprios itens); quem não marca entra na
// divisão do resto, por igual. Marcado e sem item, não consumiu nada.
function MixedDetail({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const id = useId()
  const { own, rest, division, error } = mixedCheck(draft, group)

  function toggle(memberId: string, on: boolean) {
    if (!on) {
      update({ ownOn: draft.ownOn.filter((id) => id !== memberId) })
      return
    }
    // Marcar já abre uma linha para o primeiro item
    const rows = draft.own[memberId]?.length ? draft.own[memberId] : [emptyOwnItem()]
    update({ ownOn: [...draft.ownOn, memberId], own: { ...draft.own, [memberId]: rows } })
  }

  function setRows(memberId: string, rows: OwnRow[]) {
    update({ own: { ...draft.own, [memberId]: rows } })
  }

  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={error !== null} onClick={() => flow.go('resumo')}>
          Continuar
        </Button>
      }
    >
      <div className="flex flex-col gap-1.5">
        <Heading className="text-[26px]">Alguém vai pagar só o que consumiu?</Heading>
        <HelpText>Quem não marcar entra na divisão do resto, por igual.</HelpText>
      </div>
      {sortedMembers(group).map((member) => {
        const on = draft.ownOn.includes(member.id)
        const rows = draft.own[member.id] ?? []
        const name = displayName(group, member.id)
        const filled = rows.some((row) => !isBlank(row))
        const state = !on ? 'entra na divisão' : filled ? 'paga só o que consumiu' : 'não consumiu nada'
        return (
          <Block key={member.id} selected={on} className="py-1.5">
            {/* A caixinha tem o nome da pessoa; o estado fica como descrição dela */}
            <div className="flex min-h-11 items-center gap-3">
              <label className="flex flex-grow cursor-pointer items-center gap-3 self-stretch">
                <input
                  type="checkbox"
                  checked={on}
                  onChange={(event) => toggle(member.id, event.target.checked)}
                  aria-describedby={`${id}-${member.id}`}
                  className="m-0 size-[22px] shrink-0 accent-blue-stroke"
                />
                <span className="text-base font-bold">{name}</span>
              </label>
              <span id={`${id}-${member.id}`} className="text-[13px] text-ink-2">
                {state}
              </span>
            </div>
            {on && (
              <div className="mt-1.5 flex flex-col gap-2 border-t-2 border-dashed border-line-strong pt-2.5">
                {rows.map((row, index) => (
                  <ItemFields
                    key={row.key}
                    row={row}
                    nameLabel={`Item ${index + 1} de ${name}`}
                    valueLabel={`Valor do item ${index + 1} de ${name}`}
                    removeLabel={`Tirar o item ${index + 1} de ${name}`}
                    onChange={(patch) => setRows(member.id, rows.map((other) => (other.key === row.key ? { ...other, ...patch } : other)))}
                    onRemove={() => setRows(member.id, rows.filter((other) => other.key !== row.key))}
                  />
                ))}
                <div className="flex items-center justify-between gap-2">
                  <SmallButton onClick={() => setRows(member.id, [...rows, emptyOwnItem()])}>+ Adicionar item</SmallButton>
                  <span className="text-sm font-bold tabular-nums">Total: {formatMoney(own[member.id] ?? 0)}</span>
                </div>
              </div>
            )}
          </Block>
        )
      })}
      <SumStatus
        text={division > 0 && rest >= 0 ? `Resto pra dividir: ${formatMoney(rest)} entre ${division} ${division === 1 ? 'pessoa' : 'pessoas'}.` : ''}
        error={error}
      />
    </Screen>
  )
}

// Valores: quanto cada um paga do valor da conta
function AmountsDetail({ flow }: { flow: Flow }) {
  const { draft, update } = flow
  const subtotal = subtotalOf(draft) ?? 0
  const { sum, invalid } = sumMoney(draft.amounts)
  const difference = subtotal - sum
  const error = invalid
    ? INVALID_MONEY
    : difference > 0
      ? `Faltam ${formatMoney(difference)} pra fechar a conta.`
      : difference < 0
        ? `Passou ${formatMoney(-difference)} do valor da conta.`
        : null
  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={error !== null} onClick={() => flow.go('resumo')}>
          Continuar
        </Button>
      }
    >
      <Heading>Quanto cada um paga?</Heading>
      <MoneyRows
        flow={flow}
        values={draft.amounts}
        onChange={(memberId, value) => update({ amounts: { ...draft.amounts, [memberId]: value } })}
      />
      <SumStatus text={`Somando ${formatMoney(sum)} de ${formatMoney(subtotal)}.`} error={error} />
    </Screen>
  )
}

// Porcentagem: a parte de cada um, somando 100%
function PercentagesDetail({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const id = useId()
  const { sum, invalid } = sumPercent(draft.percentages)
  const error = invalid
    ? 'Confira as porcentagens: use só números, como 33,33.'
    : sum !== 10_000
      ? `As porcentagens somam ${formatPercent(sum)}. Precisam somar 100%.`
      : null
  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={error !== null} onClick={() => flow.go('resumo')}>
          Continuar
        </Button>
      }
    >
      <Heading>Qual a parte de cada um?</Heading>
      <div className="flex flex-col gap-2.5">
        {sortedMembers(group).map((member) => (
          <div key={member.id} className="flex items-center gap-3">
            <Label htmlFor={`${id}-${member.id}`} className="flex-1 text-base font-bold">
              {displayName(group, member.id)}
            </Label>
            <div className="w-24 shrink-0">
              <TextField
                id={`${id}-${member.id}`}
                size="sm"
                inputMode="decimal"
                autoComplete="off"
                placeholder="0"
                className="text-right"
                value={draft.percentages[member.id] ?? ''}
                onChange={(event) => update({ percentages: { ...draft.percentages, [member.id]: event.target.value } })}
              />
            </div>
            <span className="text-base font-semibold">%</span>
          </div>
        ))}
      </div>
      <SumStatus text={`Somando ${formatPercent(sum)} de 100%.`} error={error} />
    </Screen>
  )
}

// Partes: quantas partes cada um paga (um casal conta como 2; 0 fica de fora)
function SharesDetail({ flow }: { flow: Flow }) {
  const { group, draft, update } = flow
  const values = consumptionPreview(draft, group, flow.launcherId)
  const total = group.members.reduce((sum, m) => sum + partsOf(draft, m.id), 0)

  function change(memberId: string, by: number) {
    const next = Math.min(MAX_PARTS, Math.max(0, partsOf(draft, memberId) + by))
    update({ parts: { ...draft.parts, [memberId]: next } })
  }

  return (
    <Screen
      header={flow.header}
      footer={
        <Button disabled={total === 0} onClick={() => flow.go('resumo')}>
          Continuar
        </Button>
      }
    >
      <div className="flex flex-col gap-1.5">
        <Heading>Quantas partes cada um paga?</Heading>
        <HelpText>Ex.: um casal conta como 2.</HelpText>
      </div>
      <ul className="m-0 flex list-none flex-col p-0">
        {sortedMembers(group).map((member) => {
          const name = displayName(group, member.id)
          const parts = partsOf(draft, member.id)
          return (
            <li key={member.id} className="flex min-h-14 items-center gap-2.5">
              <span className="flex flex-1 flex-col gap-0.5">
                <span className="text-base font-bold">{name}</span>
                <span className="text-[13px] text-ink-2 tabular-nums">{parts > 0 ? formatMoney(values[member.id] ?? 0) : 'fora da divisão'}</span>
              </span>
              <SmallButton
                className="w-11 px-0 text-xl"
                aria-label={`Uma parte a menos pra ${name}`}
                disabled={parts === 0}
                onClick={() => change(member.id, -1)}
              >
                −
              </SmallButton>
              <span className="w-7 text-center text-lg font-bold tabular-nums">{parts}</span>
              <SmallButton
                className="w-11 px-0 text-xl"
                aria-label={`Uma parte a mais pra ${name}`}
                disabled={parts === MAX_PARTS}
                onClick={() => change(member.id, 1)}
              >
                +
              </SmallButton>
            </li>
          )
        })}
      </ul>
      <SumStatus text={`${total} ${total === 1 ? 'parte' : 'partes'} no total.`} error={total === 0 ? 'Coloque pelo menos uma parte.' : null} />
    </Screen>
  )
}

// A prévia da API para um pedido (o cálculo de verdade, o mesmo de quando salvar)
function usePreview(groupId: string, key: string | null) {
  const [result, setResult] = useState<{ key: string; preview?: Preview; error?: string } | null>(null)
  useEffect(() => {
    if (key === null) return
    let active = true
    expensesApi.preview(groupId, JSON.parse(key) as ExpenseRequest).then(
      (preview) => active && setResult({ key, preview }),
      (failure: unknown) => active && setResult({ key, error: messageOf(failure) }),
    )
    return () => {
      active = false
    }
  }, [groupId, key])
  return result?.key === key ? result : null
}

// A nota de cada pessoa em "Quem paga quanto", como no protótipo: por itens, quantos itens; no
// misto, se pagou só o que consumiu ou entrou na divisão
function shareNote(split: SplitInput, memberId: string): string | null {
  if (split.method === 'items') {
    const count = (split.items ?? []).filter((item) => item.consumers?.includes(memberId)).length
    return count === 0 ? 'nada anotado' : `${count} ${count === 1 ? 'item' : 'itens'}`
  }
  if (split.method === 'mixed') {
    if (split.division?.includes(memberId)) return 'na divisão'
    return split.ownItems?.[memberId]?.length ? 'só o que consumiu' : 'não consumiu nada'
  }
  return null
}

// "Quem paga quanto": a parte de cada pessoa, com a nota da forma de dividir e os centavos a
// mais à vista
function SharesCard({ group, shares, split }: { group: Group; shares: Share[]; split: SplitInput }) {
  const byMember = new Map(shares.map((s) => [s.memberId, s]))
  return (
    <Card className="px-3.5">
      <Heading level={2} className="py-2.5">
        Quem paga quanto
      </Heading>
      {sortedMembers(group)
        .filter((m) => byMember.has(m.id))
        .map((member) => {
          const share = byMember.get(member.id)!
          const notes = [shareNote(split, member.id), share.extraCents > 0 ? extraCentsText(share.extraCents) : null].filter(Boolean)
          return (
            <Row key={member.id}>
              <span className="flex flex-1 flex-col gap-0.5 py-1.5">
                <span className="text-[15px] font-bold">{displayName(group, member.id)}</span>
                {notes.length > 0 && <span className="text-xs text-ink-2">{notes.join(' · ')}</span>}
              </span>
              <span className="text-[15px] font-bold tabular-nums">{formatMoney(share.total)}</span>
            </Row>
          )
        })}
    </Card>
  )
}

// O valor, a taxa e o total, com quem pagou
function TotalsCard({
  group,
  subtotal,
  basisPoints,
  fee,
  total,
  payment,
}: {
  group: Group
  subtotal: number
  basisPoints: number
  fee: number
  total: number
  payment: PaymentInput
}) {
  const words = WORDS[group.kind]
  return (
    <Card className="px-3.5">
      <div className="flex min-h-[46px] items-center gap-2">
        <span className="flex-1 text-[15px]">{words.subtotal}</span>
        <span className="text-[15px] font-semibold tabular-nums">{formatMoney(subtotal)}</span>
      </div>
      {fee > 0 && (
        <Row>
          <span className="flex flex-1 flex-col py-1.5">
            <span className="text-[15px]">Taxa de serviço</span>
            <span className="text-xs text-ink-2">{formatPercent(basisPoints)}, proporcional ao consumo</span>
          </span>
          <span className="text-[15px] font-semibold tabular-nums">{formatMoney(fee)}</span>
        </Row>
      )}
      <Row>
        <span className="flex flex-1 flex-col py-1.5">
          <span className="text-[15px] font-bold">Total</span>
          <span className="text-xs text-ink-2">{paidByText(group, payment)}</span>
        </span>
        <span className="text-[17px] font-bold tabular-nums">{formatMoney(total)}</span>
      </Row>
    </Card>
  )
}

// O resumo: o nome e a data, os totais, quem paga quanto (calculado pela API) e a comparação
// com a divisão por igual
function SummaryStep({ flow }: { flow: Flow }) {
  const { group, draft, update, editing, closing } = flow
  const id = useId()
  const words = WORDS[group.kind]
  const [comparing, setComparing] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // A comanda mudou enquanto a pessoa fechava: o aviso leva a ver a comanda como ficou
  const [tabChanged, setTabChanged] = useState(false)

  const request = requestOf(draft, group, editing?.version)
  // O nome não muda o cálculo: digitar nele não pede a prévia de novo
  const key = JSON.stringify({ ...request, description: '', version: undefined })
  const current = usePreview(group.id, key)
  const equalKey = comparing
    ? JSON.stringify({ ...request, description: '', version: undefined, split: { method: 'equal', participants: group.members.map((m) => m.id) } })
    : null
  const equal = usePreview(group.id, equalKey)

  async function save() {
    if (saving) return
    setSaving(true)
    setError(null)
    try {
      if (editing) {
        const saved = await expensesApi.update(group.id, editing.id, request)
        const notice: ExpenseNotice = { text: `${capitalized(words.one)} atualizada: ${saved.description}.` }
        if (saved.undoUntil) notice.undo = { expenseId: saved.id, version: saved.version }
        navigate(groupPath(group.id, 'contas'), { replace: true, state: noticeState(notice) })
      } else if (closing) {
        // Fechar a conta: os pedidos anotados enquanto a pessoa fechava ficam na comanda (escolha de 03/12/2026)
        const { expense: saved, left } = await tabApi.close(group.id, request, closing.orders)
        navigate(groupPath(group.id), {
          replace: true,
          state: noticeState({
            text: `${capitalized(words.one)} salva: ${saved.description}.${leftText(left, (order) => left.indexOf(order))}`,
            undo: { expenseId: saved.id, version: saved.version },
          }),
        })
      } else {
        const saved = await expensesApi.create(group.id, request)
        navigate(groupPath(group.id), {
          replace: true,
          state: noticeState({ text: `${capitalized(words.one)} salva: ${saved.description}.`, undo: { expenseId: saved.id, version: saved.version } }),
        })
      }
    } catch (failure) {
      // Alguém mudou (ou apagou) a conta no meio: abre a conta como ela ficou, com o aviso
      if (editing && failure instanceof ApiError && (failure.status === 409 || failure.status === 404)) {
        navigate(failure.status === 404 ? groupPath(group.id, 'contas') : expensePath(group.id, editing.id), {
          replace: true,
          state: noticeState({ text: failure.message }),
        })
        return
      }
      setError(messageOf(failure))
      setTabChanged(closing !== null && failure instanceof ApiError && failure.status === 409)
      setSaving(false)
    }
  }

  const preview = current?.preview
  return (
    <Screen
      header={flow.header}
      footer={
        <>
          {error && <ErrorText role="alert">{error}</ErrorText>}
          {tabChanged && (
            <LinkButton size="sm" className="self-start" onClick={() => navigate(groupPath(group.id))}>
              Ver a comanda
            </LinkButton>
          )}
          <Button disabled={!preview || saving} onClick={save}>
            {editing ? 'Salvar mudanças' : words.save}
          </Button>
        </>
      }
    >
      <Heading>{words.confirm}</Heading>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor={`${id}-nome`}>O que foi?</Label>
        <TextField
          id={`${id}-nome`}
          size="sm"
          autoComplete="off"
          maxLength={DESCRIPTION_MAX_LENGTH}
          value={draft.description}
          onChange={(event) => update({ description: event.target.value })}
        />
      </div>
      {group.kind === 'ongoing' && (
        <div className="flex flex-col gap-1.5">
          <Label htmlFor={`${id}-data`}>Quando foi?</Label>
          <TextField
            id={`${id}-data`}
            type="date"
            size="sm"
            max={localToday()}
            value={draft.date}
            onChange={(event) => update({ date: event.target.value })}
          />
        </div>
      )}
      {current?.error && <ErrorText role="alert">{current.error}</ErrorText>}
      {preview && (
        <>
          <TotalsCard
            group={group}
            subtotal={preview.subtotal}
            basisPoints={request.serviceFeeBasisPoints}
            fee={preview.fee}
            total={preview.total}
            payment={request.payment}
          />
          <SharesCard group={group} shares={preview.shares} split={request.split} />
          <LinkButton className="self-start" aria-expanded={comparing} onClick={() => setComparing(!comparing)}>
            {comparing ? 'Esconder a comparação' : 'Comparar com divisão igual'}
          </LinkButton>
          {comparing && equal?.preview && <CompareCard group={group} actual={preview.shares} equal={equal.preview.shares} />}
        </>
      )}
    </Screen>
  )
}

// Quanto cada um pagaria se a conta fosse dividida por igual entre todo mundo
function CompareCard({ group, actual, equal }: { group: Group; actual: Share[]; equal: Share[] }) {
  const totalOfMember = (shares: Share[], memberId: string) => shares.find((s) => s.memberId === memberId)?.total ?? 0
  return (
    <Card className="px-3.5">
      {sortedMembers(group).map((member, index) => {
        const byEqual = totalOfMember(equal, member.id)
        const difference = byEqual - totalOfMember(actual, member.id)
        const Line = index === 0 ? 'div' : Row
        return (
          <Line key={member.id} className="flex min-h-[52px] items-center gap-2">
            <span className="flex flex-1 flex-col gap-0.5 py-1.5">
              <span className="text-[15px] font-bold">{displayName(group, member.id)}</span>
              <span className="text-[13px] text-ink-2 tabular-nums">Por igual pagaria {formatMoney(byEqual)}</span>
            </span>
            <span className="text-right text-sm font-bold tabular-nums">
              {difference === 0
                ? 'mesmo valor'
                : difference > 0
                  ? `${formatMoney(difference)} a mais`
                  : `${formatMoney(-difference)} a menos`}
            </span>
          </Line>
        )
      })}
    </Card>
  )
}

// Uma conta: os totais, quem paga quanto e, para quem lançou ou admin, editar e apagar
export function ExpenseScreen({ id, expenseId }: { id: string; expenseId: string }) {
  const { group, error: groupError } = useGroup(id)
  const [expense, setExpense] = useState<Expense | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [notice, setNotice] = useState(() => noticeOf(window.history.state))
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    expensesApi.get(id, expenseId).then(
      (loaded) => active && setExpense(loaded),
      (failure: unknown) => active && setLoadError(messageOf(failure)),
    )
    return () => {
      active = false
    }
  }, [id, expenseId])

  // O aviso aparece uma vez: voltar a esta tela depois não mostra de novo
  useEffect(() => {
    if (noticeOf(window.history.state)) window.history.replaceState(null, '', window.location.pathname)
  }, [])

  const failure = groupError ?? loadError
  if (failure) return <Unavailable message={failure} backTo={groupPath(id, 'contas')} />
  if (!group || !expense) return <ScreenLoading />
  const words = WORDS[group.kind]

  async function remove() {
    if (!expense || !group || busy) return
    setBusy(true)
    setError(null)
    try {
      const removed = await expensesApi.remove(id, expense.id, expense.version)
      navigate(groupPath(id, 'contas'), {
        state: noticeState({
          text: `${capitalized(words.one)} apagada: ${expense.description}.`,
          undo: { expenseId: expense.id, version: removed.version },
        }),
      })
    } catch (caught) {
      setError(messageOf(caught))
      setBusy(false)
    }
  }

  const launcher = expense.createdById ? `Lançada por ${inlineName(group, expense.createdById)} · ` : ''
  return (
    <Screen
      header={<BackHeader title={words.title} backTo={groupPath(id, 'contas')} />}
      footer={
        expense.canEdit ? (
          confirming ? (
            <ConfirmBox>
              <p className="m-0 text-[15px] font-bold">Apagar {expense.description}?</p>
              <p className="m-0 text-sm">O saldo de todo mundo do racha muda, e a mudança fica no histórico.</p>
              {error && <ErrorText role="alert">{error}</ErrorText>}
              <Button variant="danger" disabled={busy} onClick={remove}>
                Sim, apagar
              </Button>
              <LinkButton size="sm" className="self-center" onClick={() => setConfirming(false)}>
                Cancelar
              </LinkButton>
            </ConfirmBox>
          ) : (
            <>
              <Button variant="blue" onClick={() => navigate(expensePath(id, expense.id, true))}>
                Editar
              </Button>
              <div className="flex justify-center">
                <LinkButton onClick={() => setConfirming(true)}>Apagar</LinkButton>
              </div>
            </>
          )
        ) : (
          <HelpText className="text-center">Só quem lançou ou um admin muda essa {words.one}.</HelpText>
        )
      }
    >
      {notice && (
        <Toast actionLabel="Ok" onAction={() => setNotice(null)}>
          {notice.text}
        </Toast>
      )}
      <div className="flex flex-col gap-0.5">
        <Heading>{expense.description}</Heading>
        <HelpText>
          {launcher}
          {dateLabel(expense.date)}
        </HelpText>
      </div>
      <TotalsCard
        group={group}
        subtotal={expense.subtotal}
        basisPoints={expense.serviceFeeBasisPoints}
        fee={expense.fee}
        total={expense.total}
        payment={expense.payment}
      />
      <SharesCard group={group} shares={expense.shares} split={expense.split} />
      <ItemsList group={group} expense={expense} />
    </Screen>
  )
}

// "Ver os itens" de uma conta por itens ou no misto (decisão de 21/11/2026): a tela fica limpa, e
// quem quer entender a sua parte abre a lista
function ItemsList({ group, expense }: { group: Group; expense: Expense }) {
  const [open, setOpen] = useState(false)
  const listId = useId()
  const { split } = expense
  if (split.method !== 'items' && split.method !== 'mixed') return null

  const names = (ids: string[]) =>
    sortedMembers(group)
      .filter((m) => ids.includes(m.id))
      .map((m) => displayName(group, m.id))

  let lines: { key: string; name: string; value: number; who: string }[]
  let footnote: string | null = null
  if (split.method === 'items') {
    lines = (split.items ?? []).map((item, index) => ({
      key: String(index),
      name: item.description || `Item ${index + 1}`,
      value: item.cents,
      who: joinNames(names(item.consumers ?? [])),
    }))
  } else {
    const own = split.ownItems ?? {}
    lines = sortedMembers(group).flatMap((member) =>
      (own[member.id] ?? []).map((item, index) => ({
        key: `${member.id}-${index}`,
        name: item.description || `Item ${index + 1}`,
        value: item.cents,
        who: displayName(group, member.id),
      })),
    )
    const consumed = Object.values(own).flat().reduce((sum, item) => sum + item.cents, 0)
    const division = names(split.division ?? [])
    if (division.length > 0) footnote = `O resto, ${formatMoney(expense.subtotal - consumed)}, foi dividido por igual entre ${joinNames(division)}.`
  }

  return (
    <div className="flex flex-col gap-2.5">
      <LinkButton className="self-start" aria-expanded={open} aria-controls={listId} onClick={() => setOpen(!open)}>
        {open ? 'Esconder os itens' : 'Ver os itens'}
      </LinkButton>
      {open && (
        <Card id={listId} className="px-3.5">
          <ul className="m-0 list-none p-0">
            {lines.map((line) => (
              <li key={line.key} className="flex min-h-[52px] items-center gap-2 border-t-2 border-dashed border-line py-1.5 first:border-t-0">
                <span className="flex flex-1 flex-col gap-0.5">
                  <span className="text-[15px] font-bold">{line.name}</span>
                  <span className="text-xs text-ink-2">{line.who}</span>
                </span>
                <span className="text-[15px] font-semibold tabular-nums">{formatMoney(line.value)}</span>
              </li>
            ))}
          </ul>
          {footnote && <p className="m-0 border-t-2 border-dashed border-line py-2.5 text-[13px] text-ink-2">{footnote}</p>}
        </Card>
      )}
    </div>
  )
}
