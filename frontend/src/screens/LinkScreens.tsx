import { useEffect, useId, useState } from 'react'
import { ApiError, isNotFound } from '../api/client.ts'
import { linksApi, viewApi, type GroupLink, type LinkPix, type LinkView } from '../api/links.ts'
import {
  Button,
  Card,
  Chip,
  ConfirmBox,
  ErrorText,
  Heading,
  HelpText,
  LinkButton,
  Pill,
  QrCode,
  SmallButton,
  Switch,
} from '../components/ui/index.ts'
import { formatMoney } from '../money.ts'
import { navigate } from '../router/router.ts'
import { linkChoice, rememberLinkChoice } from '../session/linkChoice.ts'
import { CopyPaste, PixChangedNotice } from './PixScreens.tsx'
import { BrandHeader, Screen, ScreenLoading } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// "05/12"
function day(at: string): string {
  return new Date(at).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })
}

// O que o link diz sobre o prazo (protótipo, com a data de verdade)
function validity(link: GroupLink): string {
  if (!link.enabled) return 'Desligado: ninguém consegue abrir.'
  if (link.expired && link.expiresAt) return `Venceu em ${day(link.expiresAt)}.`
  if (!link.expiresAt) return 'Vale até 7 dias depois de o racha encerrar.'
  return `Vale até ${day(link.expiresAt)}.`
}

// O link de consulta na engrenagem (protótipo): ligar e desligar (só admin), copiar, ver como a
// pessoa convidada vê, gerar outro (se o link vazou) e, no Racha fixo, renovar por mais 30 dias
export function LinkCard({ id }: { id: string }) {
  const labelId = useId()
  const [link, setLink] = useState<GroupLink | null>(null)
  const [busy, setBusy] = useState(false)
  const [copied, setCopied] = useState(false)
  const [replacing, setReplacing] = useState(false)
  const [status, setStatus] = useState('')
  const [failure, setFailure] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    linksApi.get(id).then(
      (loaded) => active && setLink(loaded),
      (caught: unknown) => active && setFailure(messageOf(caught)),
    )
    return () => {
      active = false
    }
  }, [id])

  async function toggle(enabled: boolean) {
    if (!link) return
    setBusy(true)
    setFailure(null)
    try {
      await linksApi.setEnabled(id, enabled)
      setLink({ ...link, enabled })
    } catch (caught) {
      setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  async function renew() {
    setBusy(true)
    setFailure(null)
    try {
      setLink(await linksApi.renew(id))
    } catch (caught) {
      setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  async function replace() {
    setBusy(true)
    setFailure(null)
    try {
      setLink(await linksApi.replace(id))
      setCopied(false)
      setReplacing(false)
      setStatus('Link novo gerado. O antigo parou de funcionar.')
    } catch (caught) {
      setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  async function copy() {
    if (!link) return
    try {
      await navigator.clipboard.writeText(link.url)
      setCopied(true)
    } catch {
      setFailure('Não deu pra copiar. Segure o link pra copiar à mão.')
    }
  }

  if (!link) return failure ? <ErrorText role="alert">{failure}</ErrorText> : null
  const token = link.url.split('/r/')[1]
  return (
    <Card className="flex flex-col gap-2 px-3.5 py-3">
      <div className="flex items-center gap-2">
        <span className="flex flex-grow flex-col gap-0.5">
          <span id={labelId} className="text-[15px] font-bold">
            Link de consulta
          </span>
          <span className="text-[13px] text-ink-2">{validity(link)}</span>
        </span>
        <Switch checked={link.enabled} onChange={toggle} labelledBy={labelId} disabled={!link.canChange || busy} />
      </div>
      <HelpText className="text-[13px]">Quem não tem conta vê quanto deve e paga pelo Pix, sem poder mudar nada.</HelpText>
      {!link.canChange && <HelpText className="text-[13px]">Só quem administra o racha muda isso.</HelpText>}
      {link.enabled && !link.expired && (
        <div className="flex flex-wrap items-center gap-3">
          <SmallButton onClick={copy}>{copied ? 'Link copiado!' : 'Copiar link'}</SmallButton>
          {token && (
            <LinkButton size="sm" onClick={() => navigate(`/r/${token}`)}>
              Ver como quem recebe o link
            </LinkButton>
          )}
        </div>
      )}
      {link.canRenew && (
        <LinkButton size="sm" className="self-start" disabled={busy} onClick={renew}>
          Renovar o link por mais 30 dias
        </LinkButton>
      )}
      {link.canChange &&
        (replacing ? (
          <ConfirmBox>
            <p className="m-0 text-[15px] font-bold">Gerar um link de consulta novo?</p>
            <p className="m-0 text-sm">
              O antigo para de funcionar pra todo mundo. É o que fazer se ele foi parar com quem não devia. Depois, mande o novo pra
              quem precisa.
            </p>
            <Button variant="danger" disabled={busy} onClick={replace}>
              Sim, gerar outro
            </Button>
            <LinkButton size="sm" className="self-center" onClick={() => setReplacing(false)}>
              Cancelar
            </LinkButton>
          </ConfirmBox>
        ) : (
          <LinkButton
            size="sm"
            className="self-start"
            disabled={busy}
            onClick={() => {
              setStatus('')
              setReplacing(true)
            }}
          >
            Gerar link de consulta novo
          </LinkButton>
        ))}
      {failure && <ErrorText role="alert">{failure}</ErrorText>}
      <p role="status" className="m-0 text-sm font-semibold empty:hidden">
        {status}
      </p>
    </Card>
  )
}

// A frase de cima da página do link, como no protótipo
function subtitle(view: LinkView, names: Map<string, string>): string {
  const opener = view.tab?.openedById ? names.get(view.tab.openedById) : null
  if (view.debts.length === 0 && view.tab && opener && view.payments.length === 0) return `Comanda aberta por ${opener}.`
  if (view.status === 'closedWithPending') return 'Encerrado com pendência.'
  if (view.status === 'settled') return 'Racha fechado. Tudo pago, sem treta.'
  if (view.debts.length > 0) return `Falta acertar ${formatMoney(view.pending)}.`
  if (view.tab || view.payments.length > 0) return 'Ninguém deve nada por enquanto.'
  return 'Nenhuma conta lançada ainda.'
}

// A página do link de consulta (/r/código), sem login (protótipo, tela "amigo"): quem deve quanto,
// o que já foi pago, a comanda e, depois do "Quem é você?", o Pix das suas dívidas
export function ViewScreen({ token }: { token: string }) {
  const [view, setView] = useState<LinkView | null>(null)
  const [error, setError] = useState<{ message: string; gone: boolean } | null>(null)
  const [me, setMe] = useState<string | null>(() => linkChoice(token))
  // O Pix da pessoa escolhida, ou por que não deu para buscar (não é o mesmo que não ter chave)
  const [pix, setPix] = useState<{ memberId: string; list?: LinkPix[]; failure?: string } | null>(null)
  const [viewAttempt, setViewAttempt] = useState(0)
  const [pixAttempt, setPixAttempt] = useState(0)

  useEffect(() => {
    let active = true
    viewApi.get(token).then(
      (loaded) => active && setView(loaded),
      (caught: unknown) => active && setError({ message: messageOf(caught), gone: isNotFound(caught) }),
    )
    return () => {
      active = false
    }
  }, [token, viewAttempt])

  // A escolha lembrada só vale se a pessoa ainda está no racha
  const chosen = view && me && view.people.some((p) => p.id === me) ? me : null

  // O Pix só é buscado depois do "Quem é você?", e só o da pessoa escolhida
  useEffect(() => {
    if (!chosen) return
    let active = true
    viewApi.pix(token, chosen).then(
      (list) => active && setPix({ memberId: chosen, list }),
      (caught: unknown) => active && setPix({ memberId: chosen, failure: messageOf(caught) }),
    )
    return () => {
      active = false
    }
  }, [token, chosen, pixAttempt])
  const current = pix?.memberId === chosen ? pix : null
  const myPix = current?.list
  const pixFailure = current?.failure

  function retryView() {
    setError(null)
    setViewAttempt((n) => n + 1)
  }

  function retryPix() {
    setPix(null)
    setPixAttempt((n) => n + 1)
  }

  function choose(memberId: string | null) {
    rememberLinkChoice(token, memberId)
    setMe(memberId)
  }

  const footer = (
    <div className="flex justify-center">
      <LinkButton onClick={() => navigate('/')}>Gostou? Crie o seu racha</LinkButton>
    </div>
  )

  if (error) {
    return (
      <Screen
        art="empty"
        header={<BrandHeader />}
        footer={
          <>
            {!error.gone && <Button onClick={retryView}>Tentar de novo</Button>}
            {footer}
          </>
        }
      >
        <Heading>{error.gone ? 'Esse link não vale mais' : 'Não deu pra abrir o link'}</Heading>
        <HelpText>{error.message}</HelpText>
      </Screen>
    )
  }
  if (!view) return <ScreenLoading />

  const names = new Map(view.people.map((p) => [p.id, p.name]))
  const name = (id: string) => names.get(id) ?? 'Alguém'
  const mine = chosen ? view.debts.filter((d) => d.from === chosen) : []

  return (
    <Screen art={view.kind} header={<BrandHeader />} footer={footer}>
      <div className="flex flex-col gap-0.5">
        <Heading>{view.name}</Heading>
        <HelpText>{subtitle(view, names)}</HelpText>
      </div>

      {view.debts.length > 0 &&
        (chosen ? (
          <div className="flex flex-col gap-3">
            <p className="m-0 text-[15px]">
              Você é <strong>{name(chosen)}</strong>.{' '}
              <LinkButton size="sm" className="inline" onClick={() => choose(null)}>
                Não é você? Trocar
              </LinkButton>
            </p>
            {mine.length > 0 && pixFailure && (
              <div className="flex flex-col gap-2">
                <ErrorText role="alert">{pixFailure}</ErrorText>
                <LinkButton size="sm" className="self-start" onClick={retryPix}>
                  Tentar de novo
                </LinkButton>
              </div>
            )}
            {mine.length === 0 ? (
              <HelpText>Você não deve nada aqui.</HelpText>
            ) : (
              mine.map((debt) => {
                const entry = myPix?.find((p) => p.to === debt.to)
                return (
                  <Card key={debt.to} className="flex flex-col gap-3 p-4">
                    <span className="text-[17px] font-bold">
                      {formatMoney(debt.amount)} pra {name(debt.to)}
                    </span>
                    {entry ? (
                      <>
                        {entry.changedAt && <PixChangedNotice name={name(debt.to)} changedAt={entry.changedAt} />}
                        <div className="flex flex-col items-center gap-2">
                          <QrCode text={entry.payload} label={`QR code do Pix de ${formatMoney(debt.amount)} pra ${name(debt.to)}`} />
                          <span className="text-[13px] text-ink-2">{entry.masked}</span>
                        </div>
                        <CopyPaste payload={entry.payload} />
                      </>
                    ) : (
                      myPix && <HelpText>{name(debt.to)} ainda não cadastrou a chave Pix. Combine o pagamento direto.</HelpText>
                    )}
                    <HelpText>Depois do pagamento, {name(debt.to)} marca como pago no app.</HelpText>
                  </Card>
                )
              })
            )}
          </div>
        ) : (
          <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
            <legend className="mb-2 p-0 font-display text-lg font-extrabold">Quem é você?</legend>
            <HelpText>Toque no seu nome pra ver o seu Pix com o valor certo.</HelpText>
            <div className="flex flex-wrap gap-2">
              {view.people.map((person) => (
                <Pill key={person.id} pressed={false} onClick={() => choose(person.id)}>
                  {person.name}
                </Pill>
              ))}
            </div>
          </fieldset>
        ))}

      {view.debts.length > 0 && (
        <Card className="px-3.5 py-0.5">
          <Heading level={2} className="py-2.5">
            Quem deve quanto
          </Heading>
          <ul className="m-0 list-none p-0">
            {view.debts.map((debt) => (
              <li key={`${debt.from}-${debt.to}`} className="flex flex-col gap-1 border-t-2 border-dashed border-line py-2.5">
                <span className="text-[15px] font-bold">
                  {name(debt.from)} <span className="tabular-nums">{formatMoney(debt.amount)}</span>
                </span>
                <span className="flex flex-wrap items-center gap-1.5">
                  <Chip variant="owing">devendo</Chip>
                  <span className="text-[13px] text-ink-2">pra {name(debt.to)}</span>
                </span>
              </li>
            ))}
          </ul>
        </Card>
      )}

      {view.payments.length > 0 && (
        <Card className="px-3.5 py-0.5">
          <Heading level={2} className="py-2.5">
            Já pagaram
          </Heading>
          <ul className="m-0 list-none p-0">
            {view.payments.map((payment, index) => (
              <li key={index} className="flex flex-col gap-1 border-t-2 border-dashed border-line py-2.5">
                <span className="text-[15px] font-bold">
                  {name(payment.from)} <span className="tabular-nums">{formatMoney(payment.amount)}</span>
                </span>
                <span className="flex flex-wrap items-center gap-1.5">
                  <Chip variant="paid">pago</Chip>
                  <span className="text-[13px] text-ink-2">pra {name(payment.to)}</span>
                </span>
              </li>
            ))}
          </ul>
        </Card>
      )}

      {view.tab && (
        <>
          <Card className="px-3.5 py-0.5">
            <div className="flex items-baseline gap-2 py-2.5">
              <Heading level={2} className="flex-grow">
                Comanda aberta
              </Heading>
              <span className="text-base font-bold tabular-nums">{formatMoney(view.tab.total)}</span>
            </div>
            <ul className="m-0 list-none p-0">
              {view.tab.orders.map((order, index) => (
                <li key={index} className="flex items-center gap-2 border-t-2 border-dashed border-line py-2.5">
                  <span className="flex flex-grow flex-col gap-0.5">
                    <span className="text-[15px] font-bold">{order.description ?? `Pedido ${index + 1}`}</span>
                    <span className="text-[13px] text-ink-2">{order.consumers.map(name).join(', ')}</span>
                  </span>
                  <span className="text-[15px] font-semibold tabular-nums">{formatMoney(order.amount)}</span>
                </li>
              ))}
            </ul>
          </Card>
          <HelpText>
            {view.debts.length > 0 || view.payments.length > 0
              ? 'Esses pedidos entram numa conta nova quando fecharem a comanda.'
              : 'A conta ainda não fechou. Quando fecharem, aparece aqui quanto cada um deve, com o Pix.'}
          </HelpText>
        </>
      )}
    </Screen>
  )
}
