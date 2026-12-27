import { useId, useState, type ReactNode } from 'react'
import type { Group } from '../api/groups.ts'
import { RECENT_PAYMENTS, type Debt, type Payment, type Settlement } from '../api/settlement.ts'
import { cx } from '../components/ui/cx.ts'
import { Card, ChevronRightIcon, Chip, Explain, Heading, Hero, HelpText, LinkButton, SmallButton } from '../components/ui/index.ts'
import { displayName, inlineName, joinNames } from '../groups/members.ts'
import { formatMoney } from '../money.ts'
import { navigate } from '../router/router.ts'
import { memberPixPath, paymentPath, paymentsPath, payPath, receivePath } from '../routes.ts'
import { CheersArt } from './Art.tsx'

// O Resumo de um racha com contas (telas 24 a 27 do protótipo): o destaque, "Quem tá devendo" e
// "Já pagaram". Sem "Pagar" e sem "Mandar no zap" até o M5, que traz o Pix e o link de consulta.
// openTab: com a comanda aberta e tudo pago até ali, o destaque diz que a comanda ainda vai entrar
export function SettlementSummary({ group, settlement, openTab = false }: { group: Group; settlement: Settlement; openTab?: boolean }) {
  return (
    <>
      <SettlementHero group={group} settlement={settlement} openTab={openTab} />
      {settlement.debts.length > 0 && <DebtsCard group={group} settlement={settlement} />}
      {settlement.payments.length > 0 && (
        <PaymentsCard group={group} payments={settlement.payments.slice(0, RECENT_PAYMENTS)}>
          {settlement.payments.length > RECENT_PAYMENTS && (
            <LinkButton size="sm" className="self-start" onClick={() => navigate(paymentsPath(group.id))}>
              Ver todos os pagamentos ({settlement.payments.length})
            </LinkButton>
          )}
        </PaymentsCard>
      )}
    </>
  )
}

const sum = (debts: Debt[]) => debts.reduce((total, debt) => total + debt.amount, 0)

// O destaque azul, com os textos do protótipo
function SettlementHero({ group, settlement, openTab }: { group: Group; settlement: Settlement; openTab: boolean }) {
  const you = settlement.balances.find((b) => b.memberId === group.you)
  const yours = you?.balance ?? 0
  const debts = settlement.debts
  let title: string
  let text: string
  let value: number | null = null
  if (debts.length === 0 && openTab) {
    title = 'Tudo pago até agora.'
    text = 'A comanda aberta entra na conta quando você fechar.'
  } else if (debts.length === 0) {
    title = group.kind === 'ongoing' ? 'Tudo certo.' : 'Racha fechado.'
    text = group.kind === 'ongoing' ? 'Ninguém deve nada agora.' : 'Tudo pago, sem treta.'
  } else if (settlement.status === 'closedWithPending') {
    title = 'Encerrado com pendência.'
    text = 'Ficou faltando acertar:'
    value = settlement.pending
  } else if (yours > 0) {
    // O que volta para você é o que as pessoas ainda te devem
    const received = you?.received ?? 0
    title = 'A conta, sem treta.'
    text = `Você pagou ${formatMoney(you?.paid ?? 0)}.${received > 0 ? ` Já voltou ${formatMoney(received)}.` : ''} Falta voltar:`
    value = sum(debts.filter((d) => d.to === group.you))
  } else if (yours < 0) {
    const mine = debts.filter((d) => d.from === group.you)
    const creditors = [...new Set(mine.map((d) => d.to))].map((id) => displayName(group, id))
    title = 'A sua parte'
    text = `Você deve pra ${joinNames(creditors)}:`
    value = sum(mine)
  } else {
    title = 'Você tá quite.'
    text = 'Falta a galera acertar entre si:'
    value = settlement.pending
  }
  return (
    <Hero className={cx(value === null && 'flex-row items-center justify-between gap-3')}>
      <div className="flex flex-col gap-1">
        <p className="m-0 font-display text-[21px] font-semibold">{title}</p>
        <p className="m-0 text-[15px]">{text}</p>
      </div>
      {value === null ? (
        <CheersArt className="cheers" />
      ) : (
        <p className="m-0 font-display text-4xl font-extrabold tabular-nums">{formatMoney(value)}</p>
      )}
    </Hero>
  )
}

// "Quem tá devendo": cada dívida, com o "Recebi" para quem recebe (ou o "Marcar como pago" para o
// admin, no lugar de quem não tem conta)
function DebtsCard({ group, settlement }: { group: Group; settlement: Settlement }) {
  return (
    <Card className="px-3.5 py-0.5">
      <Heading level={2} className="py-2.5">
        Quem tá devendo
      </Heading>
      <ul className="m-0 list-none p-0">
        {settlement.debts.map((debt) => (
          <DebtRow key={`${debt.from}-${debt.to}`} group={group} debt={debt} canChangeSimplify={settlement.canChangeSimplify} />
        ))}
      </ul>
    </Card>
  )
}

function DebtRow({ group, debt, canChangeSimplify }: { group: Group; debt: Debt; canChangeSimplify: boolean }) {
  const [open, setOpen] = useState(false)
  const explainId = useId()
  const toYou = debt.to === group.you
  const fromYou = debt.from === group.you
  const receiver = group.members.find((m) => m.id === debt.to)
  const isAdmin = group.members.some((m) => m.id === group.you && m.isAdmin)
  const amount = formatMoney(debt.amount)
  const action = toYou ? 'Recebi' : 'Marcar como pago'
  const label = `Marcar que ${inlineName(group, debt.from)} pagou ${amount}${toYou ? '' : ` pra ${displayName(group, debt.to)}`}`
  // Quem recebe e tem conta marca quando o dinheiro chegar. Se quem recebe não tem conta, quem
  // administra marca, e a regra fica nas perguntas da engrenagem (escolha de 03/12/2026)
  const waiting = !fromYou && !debt.canMark && receiver?.hasAccount ? `${receiver.name} marca como pago quando receber.` : null
  // Quem deve paga pelo Pix; sem chave de quem recebe, a linha diz isso (M5)
  const noKey = fromYou && !debt.pix ? `${displayName(group, debt.to)} ainda não cadastrou a chave Pix.` : null
  const who = debt.from === group.you ? 'você faz' : `${displayName(group, debt.from)} faz`
  const switchText = canChangeSimplify
    ? 'Dá pra desligar isso na engrenagem.'
    : 'Quem administra o racha pode desligar isso na engrenagem.'

  return (
    <li className="flex flex-col gap-1.5 border-t-2 border-dashed border-line py-2.5">
      {/* Com os dois botões ("Pagar" e "Marcar como pago") num celular, eles passam para baixo do nome */}
      <div className="flex flex-wrap items-center justify-end gap-2">
        <span className="flex min-w-0 flex-[1_1_9rem] flex-col gap-1">
          <span className="text-[15px] font-bold">
            {displayName(group, debt.from)} <span className="tabular-nums">{amount}</span>
          </span>
          <span className="flex flex-wrap items-center gap-1.5">
            <Chip variant="owing">devendo</Chip>
            {!toYou && <span className="text-[13px] text-ink-2">pra {displayName(group, debt.to)}</span>}
          </span>
        </span>
        {fromYou && debt.pix && (
          <SmallButton
            variant="pay"
            aria-label={`Pagar ${amount} pra ${displayName(group, debt.to)} com Pix`}
            onClick={() => navigate(payPath(group.id, debt.from, debt.to))}
          >
            Pagar
          </SmallButton>
        )}
        {debt.canMark && (
          <SmallButton aria-label={label} onClick={() => navigate(receivePath(group.id, debt.from, debt.to))}>
            {action}
          </SmallButton>
        )}
      </div>
      {waiting && <HelpText className="text-[13px]">{waiting}</HelpText>}
      {noKey && <HelpText className="text-[13px]">{noKey}</HelpText>}
      {toYou && (
        <LinkButton
          size="sm"
          className="self-start"
          onClick={() => navigate(debt.pix ? payPath(group.id, debt.from, debt.to) : '/perfil/pix')}
        >
          {debt.pix ? `Mostrar meu Pix pra ${displayName(group, debt.from)}` : 'Cadastrar a minha chave Pix'}
        </LinkButton>
      )}
      {/* Quem administra informa a chave de quem não tem conta (protótipo) */}
      {isAdmin && !toYou && receiver && !receiver.hasAccount && debt.receiverHasPix === false && (
        <LinkButton size="sm" className="self-start" onClick={() => navigate(memberPixPath(group.id, debt.to))}>
          Adicionar a chave Pix de {receiver.name}
        </LinkButton>
      )}
      {debt.merged && (
        <>
          <LinkButton size="sm" className="self-start" aria-expanded={open} aria-controls={explainId} onClick={() => setOpen(!open)}>
            Por que esse valor?
          </LinkButton>
          {open && (
            <Explain id={explainId}>
              Pra ter menos Pix, o Racha juntou as dívidas do grupo. Em vez de pagar uma parte pra cada pessoa, {who} uma
              transferência só, de {amount}, pra {toYou ? 'você' : displayName(group, debt.to)}. No fim, todo mundo fica com o
              mesmo saldo. {switchText}
            </Explain>
          )}
        </>
      )}
    </li>
  )
}

// "Já pagaram": cada pagamento abre a tela dele (escolha de 03/12/2026: todo mundo abre; só quem
// pode apagar vê o "Apagar este pagamento")
// title: o título do cartão (null na tela que já tem o título); backTo: para onde o "Voltar" da
// tela do pagamento leva, se não for o Resumo
export function PaymentsCard({
  group,
  payments,
  title = 'Já pagaram',
  backTo,
  children,
}: {
  group: Group
  payments: Payment[]
  title?: string | null
  backTo?: string
  children?: ReactNode
}) {
  return (
    <Card className={cx('flex flex-col px-3.5 pb-1', title ? 'pt-0.5' : 'pt-0')}>
      {title && (
        <Heading level={2} className="py-2.5">
          {title}
        </Heading>
      )}
      <ul className="m-0 list-none p-0">
        {payments.map((payment) => (
          <li key={payment.id} className={cx('border-t-2 border-dashed border-line', !title && 'first:border-t-0')}>
            <button
              type="button"
              onClick={() => navigate(paymentPath(group.id, payment.id), backTo ? { state: { back: backTo } } : undefined)}
              className="flex min-h-14 w-full cursor-pointer items-center gap-2 border-0 bg-transparent py-2 text-left text-ink"
            >
              <span className="flex flex-grow flex-col gap-1">
                <span className="text-[15px] font-bold">
                  {displayName(group, payment.from)} <span className="tabular-nums">{formatMoney(payment.amount)}</span>
                </span>
                <span className="flex flex-wrap items-center gap-1.5">
                  <Chip variant="paid">pago</Chip>
                  {payment.to !== group.you && <span className="text-[13px] text-ink-2">pra {displayName(group, payment.to)}</span>}
                </span>
              </span>
              <ChevronRightIcon size={18} className="shrink-0 text-ink-2" />
            </button>
          </li>
        ))}
      </ul>
      {children}
    </Card>
  )
}
