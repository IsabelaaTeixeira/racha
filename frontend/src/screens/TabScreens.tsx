import { useEffect, useId, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client.ts'
import type { Group } from '../api/groups.ts'
import { ORDER_DESCRIPTION_MAX_LENGTH, orderName, tabApi, type Tab } from '../api/tab.ts'
import {
  Button,
  Card,
  ChevronRightIcon,
  ErrorText,
  Heading,
  HelpText,
  Label,
  LinkButton,
  ListCard,
  MoneyField,
  Pill,
  TextField,
} from '../components/ui/index.ts'
import { noticeState } from '../expenses/notice.ts'
import { displayName, joinNames, sortedMembers } from '../groups/members.ts'
import { splitText } from '../groups/tab.ts'
import { useGroup } from '../groups/useGroup.ts'
import { formatMoney, moneyInput, parseMoney } from '../money.ts'
import { navigate } from '../router/router.ts'
import { groupPath, orderPath } from '../routes.ts'
import { BackHeader, Screen, ScreenLoading } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// "Você e Aline", na ordem da lista do racha
function consumersLine(group: Group, consumers: string[]): string {
  return joinNames(sortedMembers(group).filter((m) => consumers.includes(m.id)).map((m) => displayName(group, m.id)))
}

// O pedido (tela "pedido" do protótipo): o que chegou, quanto custou e quem pediu. Anotar e
// mudar levam de volta ao Resumo, com o aviso e o "Desfazer".
export function OrderScreen({ id, orderId }: { id: string; orderId: string | null }) {
  const { group, error: groupError } = useGroup(id)
  const [tab, setTab] = useState<Tab | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [description, setDescription] = useState<string | null>(null)
  const [value, setValue] = useState<string | null>(null)
  const [consumers, setConsumers] = useState<string[] | null>(null)
  const [touched, setTouched] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const fieldId = useId()

  useEffect(() => {
    if (!orderId) return
    let active = true
    tabApi.get(id).then(
      (loaded) => active && setTab(loaded),
      (caught: unknown) => active && setLoadError(messageOf(caught)),
    )
    return () => {
      active = false
    }
  }, [id, orderId])

  const error = groupError ?? loadError
  if (error) return <Unavailable message={error} backTo={groupPath(id)} />
  if (!group || (orderId && !tab)) return <ScreenLoading />
  const position = orderId ? (tab?.orders.findIndex((o) => o.id === orderId) ?? -1) : -1
  const editing = position >= 0 ? tab!.orders[position] : null
  if (orderId && !editing) {
    return (
      <Unavailable
        title="Esse pedido não está mais na comanda"
        message="Alguém pode ter tirado o pedido, ou a conta já fechou."
        backTo={groupPath(id)}
      />
    )
  }

  const current = group
  const typedDescription = description ?? editing?.description ?? ''
  const typedValue = value ?? (editing ? moneyInput(editing.amount) : '')
  const chosen = consumers ?? editing?.consumers ?? []
  const cents = parseMoney(typedValue)
  const amountProblem = cents === null || cents <= 0 ? 'Digite um valor maior que zero, como 24,00.' : null
  const invalid = amountProblem !== null || chosen.length === 0
  const everyone = current.members.length > 0 && current.members.every((m) => chosen.includes(m.id))
  const name = typedDescription.trim() || (editing ? orderName(editing, position) : 'Pedido')

  function toggle(memberId: string) {
    setConsumers(chosen.includes(memberId) ? chosen.filter((c) => c !== memberId) : [...chosen, memberId])
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    setTouched(true)
    if (invalid || cents === null || busy) return
    setBusy(true)
    setFailure(null)
    const request = { description: typedDescription, amount: cents, consumers: chosen }
    try {
      const saved = editing
        ? await tabApi.update(id, editing.id, { ...request, version: editing.version })
        : await tabApi.add(id, request)
      navigate(groupPath(id), {
        replace: true,
        state: noticeState({
          text: `${editing ? 'Atualizado' : 'Anotado'}: ${name}.`,
          undo: saved.undoUntil ? { orderId: saved.id, version: saved.version } : undefined,
        }),
      })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  // Tirar não pede confirmação: o aviso traz o "Desfazer" (como no protótipo)
  async function remove() {
    if (!editing || busy) return
    setBusy(true)
    setFailure(null)
    try {
      const removed = await tabApi.remove(id, editing.id, editing.version)
      navigate(groupPath(id), {
        replace: true,
        state: noticeState({ text: `Tirado da comanda: ${orderName(editing, position)}.`, undo: { orderId: editing.id, version: removed.version } }),
      })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  return (
    <form onSubmit={save} noValidate>
      <Screen
        art="quick"
        header={<BackHeader title={editing ? 'Pedido' : 'Anotar pedido'} backTo={groupPath(id)} />}
        bodyClassName="pt-8"
        footer={
          <>
            {failure && <ErrorText role="alert">{failure}</ErrorText>}
            <Button type="submit" disabled={invalid || busy}>
              {editing ? 'Salvar pedido' : 'Anotar'}
            </Button>
          </>
        }
      >
        <h1 className="m-0">
          <Label variant="question" htmlFor={`${fieldId}-pedido`}>
            O que chegou?
          </Label>
        </h1>
        <TextField
          id={`${fieldId}-pedido`}
          size="lg"
          autoComplete="off"
          placeholder="Ex.: balde de cerveja"
          maxLength={ORDER_DESCRIPTION_MAX_LENGTH}
          value={typedDescription}
          onChange={(event) => setDescription(event.target.value)}
        />
        <div className="flex flex-col gap-1.5">
          <Label htmlFor={`${fieldId}-valor`}>Quanto custou</Label>
          <MoneyField
            id={`${fieldId}-valor`}
            placeholder="0,00"
            value={typedValue}
            onChange={(event) => setValue(event.target.value)}
            onBlur={() => setTouched(true)}
            aria-invalid={touched && typedValue.trim() !== '' && amountProblem !== null}
            aria-describedby={touched && typedValue.trim() !== '' && amountProblem ? `${fieldId}-erro` : undefined}
          />
          {touched && typedValue.trim() !== '' && amountProblem && (
            <ErrorText id={`${fieldId}-erro`} role="alert">
              {amountProblem}
            </ErrorText>
          )}
        </div>
        <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
          <legend className="mb-2.5 p-0 text-sm font-semibold">Quem pediu?</legend>
          <div className="flex flex-wrap gap-2">
            {/* O pedido da mesa toda (escolha de 03/12/2026) */}
            <Pill pressed={everyone} onClick={() => setConsumers(everyone ? [] : current.members.map((m) => m.id))}>
              Todo mundo
            </Pill>
            {sortedMembers(current).map((member) => (
              <Pill key={member.id} pressed={chosen.includes(member.id)} onClick={() => toggle(member.id)}>
                {displayName(current, member.id)}
              </Pill>
            ))}
          </div>
          <p className="m-0 text-sm text-ink-2 tabular-nums" aria-live="polite">
            {splitText(current, cents, chosen)}
          </p>
        </fieldset>
        {editing && (
          <LinkButton size="sm" className="self-start text-error" onClick={remove} disabled={busy}>
            Tirar da comanda
          </LinkButton>
        )}
      </Screen>
    </form>
  )
}

function Unavailable({ title = 'Não deu pra abrir', message, backTo }: { title?: string; message: string; backTo: string }) {
  return (
    <Screen art="empty" header={<BackHeader title="Racha" backTo={backTo} />} footer={<Button onClick={() => navigate(backTo)}>Voltar</Button>}>
      <Heading>{title}</Heading>
      <HelpText>{message}</HelpText>
    </Screen>
  )
}

// O cartão "Comanda aberta" do Resumo (protótipo): o total e cada pedido, que abre para mudar
export function TabCard({ group, tab }: { group: Group; tab: Tab }) {
  return (
    <>
      <Card className="px-3.5 py-0.5">
        <div className="flex items-baseline gap-2 py-2.5">
          <Heading level={2} className="flex-grow">
            Comanda aberta
          </Heading>
          <span className="text-base font-bold tabular-nums">{formatMoney(tab.total)}</span>
        </div>
        <ul className="m-0 list-none p-0">
          {tab.orders.map((order, position) => {
            const label = orderName(order, position)
            const who = consumersLine(group, order.consumers)
            return (
              <li key={order.id} className="border-t-2 border-dashed border-line">
                <button
                  type="button"
                  aria-label={`Mudar ${label}: ${formatMoney(order.amount)}, de ${who}`}
                  onClick={() => navigate(orderPath(group.id, order.id))}
                  className="flex min-h-14 w-full cursor-pointer items-center gap-2 border-0 bg-transparent py-2 text-left text-ink"
                >
                  <span className="flex flex-grow flex-col gap-0.5">
                    <span className="text-[15px] font-bold">{label}</span>
                    <span className="text-[13px] text-ink-2">{who}</span>
                  </span>
                  <span className="text-[15px] font-semibold tabular-nums">{formatMoney(order.amount)}</span>
                  <ChevronRightIcon size={18} className="shrink-0 text-ink-2" />
                </button>
              </li>
            )
          })}
        </ul>
      </Card>
      <HelpText>Anote cada pedido quando chegar. No fim, feche a conta e confira com a do bar.</HelpText>
    </>
  )
}

// Na aba Contas, a comanda aparece como um cartão que leva ao Resumo (escolha de 19/11/2026)
export function TabSummaryCard({ tab, onOpen }: { tab: Tab; onOpen: () => void }) {
  const count = tab.orders.length
  const sub = `${count} ${count === 1 ? 'pedido anotado' : 'pedidos anotados'} até agora`
  return (
    <ListCard onClick={onOpen} aria-label={`Ver a comanda aberta: ${sub}, ${formatMoney(tab.total)}`}>
      <span className="flex w-full items-center gap-2">
        <span className="flex flex-grow flex-col gap-0.5">
          <span className="text-base font-bold">Comanda aberta</span>
          <span className="text-[13px] text-ink-2">{sub}</span>
        </span>
        <span className="text-[15px] font-bold whitespace-nowrap tabular-nums">{formatMoney(tab.total)}</span>
        <ChevronRightIcon size={18} className="shrink-0 text-ink-2" />
      </span>
    </ListCard>
  )
}
