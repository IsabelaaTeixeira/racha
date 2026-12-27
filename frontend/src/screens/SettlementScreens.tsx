import { useId, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client.ts'
import type { Group } from '../api/groups.ts'
import { settlementApi, type Payment } from '../api/settlement.ts'
import {
  Button,
  Card,
  ChevronRightIcon,
  ConfirmBox,
  ErrorText,
  Heading,
  HelpText,
  Label,
  LinkButton,
  MoneyField,
} from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { noticeState } from '../expenses/notice.ts'
import { momentLabel } from '../groups/history.ts'
import { displayName, inlineName } from '../groups/members.ts'
import { useGroup } from '../groups/useGroup.ts'
import { useSettlement } from '../groups/useSettlement.ts'
import { formatMoney, moneyInput, parseMoney } from '../money.ts'
import { navigate, useLocation } from '../router/router.ts'
import { groupPath, paymentsPath, settingsPath } from '../routes.ts'
import { PaymentsCard } from './SettlementParts.tsx'
import { BackHeader, Screen, ScreenLoading } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

function Unavailable({ title = 'Não deu pra abrir', message, backTo }: { title?: string; message: string; backTo: string }) {
  return (
    <Screen art="empty" header={<BackHeader title="Racha" backTo={backTo} />} footer={<Button onClick={() => navigate(backTo)}>Voltar</Button>}>
      <Heading>{title}</Heading>
      <HelpText>{message}</HelpText>
    </Screen>
  )
}

// O racha e o acerto dele, carregados juntos, para as telas de pagamento
function useSettlementScreen(id: string) {
  const { group, error: groupError } = useGroup(id)
  const { settlement, error: settlementError } = useSettlement(id)
  return { group, settlement, error: groupError ?? settlementError }
}

// "Recebi" (escolha de 21/11/2026): uma tela curta, com o valor todo já preenchido. Um
// pagamento parcial é só mudar o número. A forma de pagamento não é perguntada.
export function ReceiveScreen({ id, from, to }: { id: string; from: string; to: string }) {
  const { group, settlement, error } = useSettlementScreen(id)
  const fieldId = useId()
  const [value, setValue] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  if (error) return <Unavailable message={error} backTo={groupPath(id)} />
  if (!group || !settlement) return <ScreenLoading />
  const debt = settlement.debts.find((d) => d.from === from && d.to === to)
  if (!debt) {
    return (
      <Unavailable
        title="Essa dívida não existe mais"
        message="Alguém pode ter marcado o pagamento, ou uma conta mudou. Veja como ficou o acerto."
        backTo={groupPath(id)}
      />
    )
  }
  if (!debt.canMark) {
    return (
      <Unavailable
        message="Só quem recebe marca como pago. Se quem recebe não tem conta, quem administra o racha marca."
        backTo={groupPath(id)}
      />
    )
  }

  const current = group
  const owed = debt.amount
  const typed = value ?? moneyInput(owed)
  const cents = parseMoney(typed)
  const problem =
    cents === null || cents <= 0
      ? 'O valor precisa ser maior que zero.'
      : cents > owed
        ? `O pagamento não pode passar do que falta: ${formatMoney(owed)}.`
        : null
  // Com o campo vazio, só o botão fica travado; o erro aparece quando há algo digitado
  const shownProblem = typed.trim() ? problem : null

  const toYou = to === current.you
  const fromYou = from === current.you
  const toName = displayName(current, to)
  const question = toYou
    ? `Quanto ${displayName(current, from)} te pagou?`
    : fromYou
      ? `Quanto você pagou pra ${toName}?`
      : `Quanto ${displayName(current, from)} pagou pra ${toName}?`
  const help = `${displayName(current, from)} deve ${formatMoney(owed)} pra ${toYou ? 'você' : toName}. Se pagou só uma parte, mude o valor.`

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (problem || cents === null || busy) return
    setBusy(true)
    setFailure(null)
    try {
      const payment = await settlementApi.record(id, from, to, cents)
      navigate(groupPath(id), {
        replace: true,
        state: noticeState({
          text: `Marcado: ${inlineName(current, from)} pagou ${formatMoney(cents)}${toYou ? '' : ` pra ${toName}`}.`,
          undo: { paymentId: payment.id },
        }),
      })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate>
      <Screen
        header={<BackHeader title={current.name} backTo={groupPath(id)} />}
        bodyClassName="pt-8"
        footer={
          <>
            {failure && <ErrorText role="alert">{failure}</ErrorText>}
            <Button type="submit" disabled={problem !== null || busy}>
              Marcar como pago
            </Button>
          </>
        }
      >
        <h1 className="m-0">
          <Label variant="question" htmlFor={fieldId}>
            {question}
          </Label>
        </h1>
        <MoneyField
          id={fieldId}
          size="lg"
          value={typed}
          onChange={(event) => setValue(event.target.value)}
          aria-invalid={shownProblem !== null}
          aria-describedby={`${fieldId}-ajuda${shownProblem ? ` ${fieldId}-erro` : ''}`}
        />
        {shownProblem && (
          <ErrorText id={`${fieldId}-erro`} role="alert">
            {shownProblem}
          </ErrorText>
        )}
        <HelpText id={`${fieldId}-ajuda`}>{help}</HelpText>
      </Screen>
    </form>
  )
}

// Para onde o "Voltar" da tela de um pagamento leva: a lista de todos, se veio de lá
function backOf(state: unknown): string | null {
  return state && typeof state === 'object' && 'back' in state && typeof state.back === 'string' ? state.back : null
}

// "Diego te pagou R$ 66,00.", "Você pagou R$ 30,00 pra Aline." ou "Diego pagou R$ 15,00 pra Aline."
function paymentSentence(group: Group, payment: Payment): string {
  const amount = formatMoney(payment.amount)
  if (payment.to === group.you) return `${displayName(group, payment.from)} te pagou ${amount}.`
  return `${displayName(group, payment.from)} pagou ${amount} pra ${displayName(group, payment.to)}.`
}

// A tela de um pagamento (escolha de 21/11/2026): quem pagou a quem, quanto, quem marcou e
// quando, e o "Apagar este pagamento" para quem pode apagar, com confirmação
export function PaymentScreen({ id, paymentId }: { id: string; paymentId: string }) {
  const { group, settlement, error } = useSettlementScreen(id)
  const back = backOf(useLocation().state) ?? groupPath(id)
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  if (error) return <Unavailable message={error} backTo={groupPath(id)} />
  if (!group || !settlement) return <ScreenLoading />
  const payment = settlement.payments.find((p) => p.id === paymentId)
  if (!payment) {
    return <Unavailable title="Esse pagamento não existe mais" message="Alguém pode ter apagado." backTo={back} />
  }

  const current = group
  const found = payment
  const amount = formatMoney(found.amount)
  const whose = found.from === current.you ? 'o seu pagamento' : `o pagamento de ${displayName(current, found.from)}`
  const marker = found.recordedById ? ` por ${inlineName(current, found.recordedById)}` : ''
  const receiver = current.members.find((m) => m.id === found.to)

  async function remove() {
    if (busy) return
    setBusy(true)
    setFailure(null)
    try {
      await settlementApi.remove(id, found.id)
      navigate(groupPath(id), {
        replace: true,
        state: noticeState({ text: `Apagado: ${whose} (${amount}).`, undo: { paymentId: found.id } }),
      })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  return (
    <Screen
      header={<BackHeader title="Pagamento" backTo={back} />}
      footer={
        found.canDelete ? (
          confirming ? (
            <ConfirmBox>
              <p className="m-0 text-[15px] font-bold">
                Apagar {whose} ({amount})?
              </p>
              <p className="m-0 text-sm">A dívida volta para a lista, e a mudança fica no histórico.</p>
              {failure && <ErrorText role="alert">{failure}</ErrorText>}
              <Button variant="danger" disabled={busy} onClick={remove}>
                Sim, apagar
              </Button>
              <LinkButton size="sm" className="self-center" onClick={() => setConfirming(false)}>
                Cancelar
              </LinkButton>
            </ConfirmBox>
          ) : (
            <Button variant="light" onClick={() => setConfirming(true)}>
              Apagar este pagamento
            </Button>
          )
        ) : (
          <HelpText className="text-center">
            {receiver?.hasAccount ? 'Só quem recebeu apaga este pagamento.' : 'Só quem administra o racha apaga este pagamento.'}
          </HelpText>
        )
      }
    >
      <div className="flex flex-col gap-1.5">
        <Heading>{paymentSentence(current, found)}</Heading>
        <HelpText>
          Marcado{marker} {momentLabel(found.recordedAt)}.
        </HelpText>
      </div>
    </Screen>
  )
}

// "Ver todos os pagamentos": a lista completa, do mais recente para o mais antigo
export function PaymentsScreen({ id }: { id: string }) {
  const { group, settlement, error } = useSettlementScreen(id)

  if (error) return <Unavailable message={error} backTo={groupPath(id)} />
  if (!group || !settlement) return <ScreenLoading />
  return (
    <Screen header={<BackHeader title={group.name} backTo={groupPath(id)} />}>
      <Heading>Já pagaram</Heading>
      {settlement.payments.length === 0 ? (
        <HelpText>Nenhum pagamento marcado ainda.</HelpText>
      ) : (
        <PaymentsCard group={group} payments={settlement.payments} title={null} backTo={paymentsPath(id)} />
      )}
    </Screen>
  )
}

// As perguntas frequentes do acerto (pedido de 03/12/2026), na engrenagem do racha. Os textos
// esperam a revisão dela.
const QUESTIONS: ReadonlyArray<{ question: string; answer: string }> = [
  {
    question: 'Quem marca um pagamento como pago?',
    answer:
      'Quem recebeu o dinheiro: assim ninguém marca que pagou sem a outra pessoa confirmar. Se quem recebeu está no racha só com o nome, sem conta no app, quem administra o racha marca no lugar.',
  },
  {
    question: 'Dá pra pagar só uma parte?',
    answer: 'Dá. Quem recebe marca o valor que chegou, e o resto continua em “Quem tá devendo”.',
  },
  {
    question: 'Por que eu pago pra alguém que não pagou nada por mim?',
    answer:
      'É a simplificação das dívidas: o Racha junta as dívidas do grupo para cada pessoa fazer o mínimo de Pix. O que cada um paga ou recebe no total continua o mesmo; só muda pra quem vai. Quem administra o racha pode desligar a simplificação aqui na engrenagem, e aí cada pessoa paga a quem pagou por ela.',
  },
  {
    question: 'Marquei um pagamento errado. E agora?',
    answer:
      'Toque no pagamento em “Já pagaram” e apague. A dívida volta para a lista, e a mudança fica no histórico. Quem pode marcar o pagamento pode apagar.',
  },
  {
    question: 'Uma conta mudou depois que alguém pagou. O que acontece?',
    answer:
      'O pagamento continua valendo, e as dívidas são refeitas. Se alguém pagou a mais, a dívida aparece ao contrário: quem recebeu passa a devolver a diferença.',
  },
  {
    question: 'Quando o racha se encerra?',
    answer:
      'O Racha rápido se encerra sozinho quando tudo é pago e vai para “Ver rachas encerrados”, no início. Quem administra também pode encerrar antes, com pendência: quem deve continua aparecendo, e dá pra marcar o que for pago depois. Lançar outra conta reabre o racha. O Racha fixo não se encerra.',
  },
  {
    question: 'Por que não dá pra apagar o racha?',
    answer: 'Só dá pra apagar quando ninguém deve nada, para nenhuma dívida sumir sem ser paga.',
  },
]

function Question({ question, answer }: { question: string; answer: string }) {
  const [open, setOpen] = useState(false)
  const answerId = useId()
  return (
    <li className="border-t-2 border-dashed border-line first:border-t-0">
      <button
        type="button"
        aria-expanded={open}
        aria-controls={answerId}
        onClick={() => setOpen(!open)}
        className="flex min-h-14 w-full cursor-pointer items-center gap-2 border-0 bg-transparent py-2 text-left text-[15px] font-bold text-ink"
      >
        <span className="flex-grow">{question}</span>
        <ChevronRightIcon size={18} className={cx('shrink-0 text-ink-2 transition-transform', open && 'rotate-90')} />
      </button>
      {open && (
        <p id={answerId} className="m-0 pb-3 text-sm leading-[1.45]">
          {answer}
        </p>
      )}
    </li>
  )
}

export function SettleHelpScreen({ id }: { id: string }) {
  return (
    <Screen header={<BackHeader title="Configurações" backTo={settingsPath(id)} />}>
      <Heading>Como funciona o acerto?</Heading>
      <Card className="px-3.5 py-0.5">
        <ul className="m-0 list-none p-0">
          {QUESTIONS.map((item) => (
            <Question key={item.question} question={item.question} answer={item.answer} />
          ))}
        </ul>
      </Card>
    </Screen>
  )
}
