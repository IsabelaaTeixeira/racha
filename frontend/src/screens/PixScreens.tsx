import { useEffect, useId, useState, type FormEvent, type ReactNode } from 'react'
import { ApiError } from '../api/client.ts'
import type { Group } from '../api/groups.ts'
import { linksApi, type GroupLink } from '../api/links.ts'
import { PIX_TYPES, pixApi, type PixKey, type PixKeyType } from '../api/pix.ts'
import {
  Button,
  Card,
  CheckCard,
  CodeBlock,
  ErrorText,
  Explain,
  Heading,
  HelpText,
  Label,
  LinkButton,
  Pill,
  QrCode,
  StepList,
  TextField,
} from '../components/ui/index.ts'
import { agoLabel } from '../groups/history.ts'
import { displayName } from '../groups/members.ts'
import { useGroup } from '../groups/useGroup.ts'
import { useSettlement } from '../groups/useSettlement.ts'
import { chargeMessage, paidMessage, whatsappUrl } from '../groups/zap.ts'
import { formatMoney } from '../money.ts'
import { navigate } from '../router/router.ts'
import { groupPath, memberPixPath, personPath } from '../routes.ts'
import { useSession } from '../session/context.ts'
import { forgetPendingPix, pendingPix, rememberPendingPix } from '../session/pendingPix.ts'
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

// Um link que abre o WhatsApp com a mensagem pronta
function ZapLink({ text, children }: { text: string; children: ReactNode }) {
  return (
    <a
      href={whatsappUrl(text)}
      target="_blank"
      rel="noopener noreferrer"
      className="self-start py-2 text-[13px] font-bold text-link underline hover:text-link-hover"
    >
      {children}
    </a>
  )
}

// O copia e cola, com o botão de copiar
export function CopyPaste({ payload }: { payload: string }) {
  const [copied, setCopied] = useState(false)
  const [failed, setFailed] = useState(false)

  async function copy() {
    try {
      await navigator.clipboard.writeText(payload)
      setCopied(true)
      setFailed(false)
    } catch {
      setFailed(true)
    }
  }

  return (
    <div className="flex flex-col gap-2">
      <span className="text-sm font-semibold">Pix copia e cola</span>
      <CodeBlock>{payload}</CodeBlock>
      <Button variant="light" onClick={copy}>
        {copied ? 'Código copiado!' : 'Copiar código'}
      </Button>
      {failed && <ErrorText role="alert">Não deu pra copiar. Segure o código pra copiar à mão.</ErrorText>}
    </div>
  )
}

// Quem vai pagar vê que a chave de quem recebe mudou nos últimos 7 dias (escolha de 26/12/2026):
// alguém com o celular desbloqueado da pessoa pode ter trocado, e o banco mostra o nome certo
export function PixChangedNotice({ name, changedAt }: { name: string; changedAt: string }) {
  return (
    <Explain role="note">
      <strong>
        A chave Pix de {name} mudou {agoLabel(changedAt)}.
      </strong>{' '}
      Confira o nome de quem recebe no app do banco antes de pagar.
    </Explain>
  )
}

// A tela do Pix de uma dívida (protótipo): quem deve paga ("Pagar"); quem recebe mostra o próprio
// Pix na mesa ("Mostrar meu Pix") e pode cobrar pelo WhatsApp
export function PayScreen({ id, from, to }: { id: string; from: string; to: string }) {
  const { group, error: groupError } = useGroup(id)
  const { settlement, error: settlementError } = useSettlement(id)
  const [link, setLink] = useState<GroupLink | null>(null)

  useEffect(() => {
    let active = true
    linksApi.get(id).then(
      (loaded) => active && setLink(loaded),
      () => undefined,
    )
    return () => {
      active = false
    }
  }, [id])

  const error = groupError ?? settlementError
  if (error) return <Unavailable message={error} backTo={groupPath(id)} />
  if (!group || !settlement) return <ScreenLoading />
  const debt = settlement.debts.find((d) => d.from === from && d.to === to)
  const paying = from === group.you
  if (!debt || (!paying && to !== group.you)) {
    return (
      <Unavailable
        title="Essa dívida não existe mais"
        message="Alguém pode ter marcado o pagamento, ou uma conta mudou. Veja como ficou o acerto."
        backTo={groupPath(id)}
      />
    )
  }

  const current: Group = group
  const receiver = displayName(current, to)
  const debtor = displayName(current, from)
  const amount = formatMoney(debt.amount)
  const informer = debt.pix?.informedById ? displayName(current, debt.pix.informedById) : null
  const linkWorks = link !== null && link.enabled && !link.expired

  return (
    <Screen header={<BackHeader title={paying ? 'Pagar' : 'Meu Pix'} backTo={groupPath(id)} />}>
      <div className="flex flex-col gap-1">
        <Heading>{amount}</Heading>
        <HelpText>{paying ? `Pra ${receiver}, do ${current.name}.` : `${debtor} te paga, do ${current.name}.`}</HelpText>
      </div>
      {debt.pix ? (
        <>
          {paying && debt.pix.changedAt && <PixChangedNotice name={receiver} changedAt={debt.pix.changedAt} />}
          <Card className="flex flex-col items-center gap-3 p-4">
            <QrCode text={debt.pix.payload} label={`QR code do Pix de ${amount} pra ${paying ? receiver : 'você'}`} />
            <span className="text-center text-[13px] text-ink-2">
              {debt.pix.masked}
              {informer ? ` · informada por ${informer}` : ''}
            </span>
          </Card>
          <CopyPaste payload={debt.pix.payload} />
          {paying ? (
            <>
              <div className="flex flex-col gap-1.5">
                <span className="text-sm font-semibold">Como pagar no app do banco</span>
                <StepList>
                  <li>Abra o app do seu banco e escolha Pix.</li>
                  <li>Escaneie o QR code, ou cole o código do Pix copia e cola.</li>
                  <li>Confira o valor e o nome de quem recebe, e confirme.</li>
                </StepList>
              </div>
              <HelpText>Depois do pagamento, {receiver} marca como pago no app.</HelpText>
              {/* Só quem recebe marca como pago; o aviso ajuda a lembrar (escolha de 05/12/2026) */}
              <ZapLink text={paidMessage(receiver, debt.amount, current.name)}>Avisar {receiver} no zap</ZapLink>
            </>
          ) : (
            <>
              <HelpText>Mostre o QR pra {debtor} pagar. Depois, toque em “Recebi” no Resumo.</HelpText>
              {linkWorks ? (
                <ZapLink text={chargeMessage(debtor, debt.amount, current.name, link.url)}>Cobrar {debtor} no zap</ZapLink>
              ) : (
                link && <HelpText>O link de consulta está desligado. Dá pra ligar na engrenagem.</HelpText>
              )}
            </>
          )}
        </>
      ) : paying ? (
        <HelpText>{receiver} ainda não cadastrou a chave Pix. Combine o pagamento direto, e {receiver} marca como pago no app.</HelpText>
      ) : (
        <>
          <HelpText>Você ainda não cadastrou a sua chave Pix.</HelpText>
          <Button onClick={() => navigate('/perfil/pix')}>Cadastrar a minha chave Pix</Button>
        </>
      )}
    </Screen>
  )
}

// O formulário da chave: o tipo (a aleatória primeiro, por privacidade) e a chave
function PixKeyForm({
  initial,
  submitLabel,
  busy,
  error,
  extra,
  canSubmit = true,
  onSubmit,
}: {
  initial: { type: PixKeyType; value: string } | null
  submitLabel: string
  busy: boolean
  error: ReactNode
  extra?: ReactNode
  canSubmit?: boolean
  onSubmit: (type: PixKeyType, value: string) => void
}) {
  const id = useId()
  const [type, setType] = useState<PixKeyType>(initial?.type ?? 'random')
  const [value, setValue] = useState(initial?.value ?? '')
  const option = PIX_TYPES.find((t) => t.id === type)!

  function submit(event: FormEvent) {
    event.preventDefault()
    if (value.trim() && canSubmit && !busy) onSubmit(type, value.trim())
  }

  return (
    <form onSubmit={submit} className="flex flex-col gap-3" noValidate>
      <div role="group" aria-labelledby={`${id}-tipo`} className="flex flex-col gap-2">
        <span id={`${id}-tipo`} className="text-sm font-semibold">
          Tipo da chave
        </span>
        <div className="flex flex-wrap gap-2">
          {PIX_TYPES.map((t) => (
            <Pill key={t.id} pressed={type === t.id} onClick={() => setType(t.id)}>
              {t.label}
            </Pill>
          ))}
        </div>
      </div>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor={`${id}-chave`}>{option.label}</Label>
        <TextField
          id={`${id}-chave`}
          size="sm"
          autoComplete="off"
          inputMode={option.inputMode}
          placeholder={option.placeholder}
          value={value}
          onChange={(event) => setValue(event.target.value)}
        />
        <HelpText>A chave aleatória é a mais segura: não mostra o seu CPF, telefone nem e-mail pra ninguém.</HelpText>
      </div>
      {extra}
      {error}
      <Button type="submit" disabled={!value.trim() || !canSubmit || busy}>
        {submitLabel}
      </Button>
    </form>
  )
}

// A sua chave Pix, no perfil. Trocar pede um login recente: com o login antigo, a tela avisa e
// leva ao login, guardando o que foi digitado (escolha de 05/12/2026)
export function OwnPixScreen() {
  const { signOut } = useSession()
  const [key, setKey] = useState<PixKey | null | undefined>(undefined)
  const [editing, setEditing] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [reauth, setReauth] = useState<{ type: PixKeyType; value: string } | null>(null)
  const [status, setStatus] = useState('')
  // A chave digitada antes de entrar de novo: o formulário abre com ela, até salvar
  const [resumed, setResumed] = useState(pendingPix)

  useEffect(() => {
    forgetPendingPix()
    let active = true
    pixApi.own().then(
      (loaded) => active && setKey(loaded ?? null),
      (caught: unknown) => active && setFailure(messageOf(caught)),
    )
    return () => {
      active = false
    }
  }, [])

  async function save(type: PixKeyType, value: string) {
    setBusy(true)
    setFailure(null)
    setStatus('')
    try {
      setKey(await pixApi.setOwn(type, value))
      setEditing(false)
      setResumed(null)
      setStatus('Chave Pix salva. Mandamos um aviso pro seu e-mail.')
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) setReauth({ type, value })
      else setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  async function signInAgain() {
    if (!reauth) return
    rememberPendingPix(reauth)
    // Sai desta sessão (antiga) e entra de novo: a sessão nova vale para trocar a chave
    try {
      await signOut()
    } finally {
      navigate('/entrar', { replace: true })
    }
  }

  async function remove() {
    setBusy(true)
    setFailure(null)
    try {
      await pixApi.removeOwn()
      setKey(null)
      setStatus('Chave Pix apagada.')
    } catch (caught) {
      setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  if (key === undefined && !failure) return <ScreenLoading />
  const showForm = editing || key === null || resumed !== null
  return (
    <Screen art="key" header={<BackHeader title="Perfil" backTo="/perfil" />}>
      <Heading>Sua chave Pix</Heading>
      <HelpText>Quem te deve paga pelo QR code com o valor certo. A chave aparece sempre escondida em parte.</HelpText>
      {key && !showForm && (
        <Card className="flex flex-col gap-2 p-4">
          <span className="text-[15px] font-bold">{key.masked}</span>
          <div className="flex gap-4">
            <LinkButton size="sm" onClick={() => setEditing(true)}>
              Trocar a chave
            </LinkButton>
            <LinkButton size="sm" className="text-error" disabled={busy} onClick={remove}>
              Apagar a chave
            </LinkButton>
          </div>
        </Card>
      )}
      {showForm && (
        <PixKeyForm
          initial={resumed}
          submitLabel="Salvar a chave"
          busy={busy}
          onSubmit={save}
          error={
            reauth ? (
              <div className="flex flex-col gap-2" role="alert">
                <ErrorText>Por segurança, entre de novo antes de trocar a chave Pix.</ErrorText>
                <Button variant="light" onClick={signInAgain}>
                  Entrar de novo
                </Button>
              </div>
            ) : (
              failure && <ErrorText role="alert">{failure}</ErrorText>
            )
          }
        />
      )}
      {!showForm && failure && <ErrorText role="alert">{failure}</ErrorText>}
      <p role="status" className="m-0 text-sm font-semibold empty:hidden">
        {status}
      </p>
    </Screen>
  )
}

// A chave Pix de quem não tem conta (só quem administra informa, com a autorização da pessoa)
export function MemberPixScreen({ id, memberId }: { id: string; memberId: string }) {
  const { group, error } = useGroup(id)
  const [key, setKey] = useState<PixKey | null | undefined>(undefined)
  const [authorized, setAuthorized] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    pixApi.member(id, memberId).then(
      (loaded) => active && setKey(loaded ?? null),
      (caught: unknown) => active && setFailure(messageOf(caught)),
    )
    return () => {
      active = false
    }
  }, [id, memberId])

  if (error) return <Unavailable message={error} backTo={groupPath(id)} />
  if (!group || (key === undefined && !failure)) return <ScreenLoading />
  const member = group.members.find((m) => m.id === memberId)
  if (!member) return <Unavailable message="Essa pessoa não está no racha." backTo={groupPath(id, 'pessoas')} />
  const back = personPath(id, memberId)
  const current = group

  async function save(type: PixKeyType, value: string) {
    setBusy(true)
    setFailure(null)
    try {
      await pixApi.setMember(id, memberId, type, value)
      navigate(back, { replace: true })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  async function remove() {
    setBusy(true)
    setFailure(null)
    try {
      await pixApi.removeMember(id, memberId)
      setKey(null)
    } catch (caught) {
      setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Screen art="key" header={<BackHeader title={member.name} backTo={back} />}>
      <Heading>Chave Pix de {member.name}</Heading>
      <HelpText>{member.name} não tem conta no app. Quem deve pra {member.name} paga por essa chave.</HelpText>
      {key && (
        <Card className="flex flex-col gap-2 p-4">
          <span className="text-[15px] font-bold">{key.masked}</span>
          {key.informedById && <span className="text-[13px] text-ink-2">Informada por {displayName(current, key.informedById)}</span>}
          <LinkButton size="sm" className="self-start text-error" disabled={busy} onClick={remove}>
            Apagar a chave
          </LinkButton>
        </Card>
      )}
      <PixKeyForm
        initial={null}
        submitLabel={key ? 'Trocar a chave' : 'Salvar a chave'}
        busy={busy}
        canSubmit={authorized}
        onSubmit={save}
        extra={
          <CheckCard checked={authorized} onChange={setAuthorized}>
            <span className="text-[15px] font-semibold">{member.name} me passou esta chave pra receber</span>
          </CheckCard>
        }
        error={failure && <ErrorText role="alert">{failure}</ErrorText>}
      />
    </Screen>
  )
}

// O cartão da sua chave no perfil: a chave mascarada, ou o convite para cadastrar
export function OwnPixCard() {
  const [key, setKey] = useState<PixKey | null | undefined>(undefined)

  useEffect(() => {
    let active = true
    pixApi.own().then(
      (loaded) => active && setKey(loaded ?? null),
      () => active && setKey(null),
    )
    return () => {
      active = false
    }
  }, [])

  if (key === undefined) return null
  return (
    <Card className="flex flex-col gap-1 p-4">
      <span className="text-[15px] font-bold">Chave Pix</span>
      <span className="text-[13px] text-ink-2">{key ? key.masked : 'Pra quem te deve pagar pelo QR code com o valor certo.'}</span>
      <LinkButton size="sm" className="self-start" onClick={() => navigate('/perfil/pix')}>
        {key ? 'Trocar ou apagar a chave' : 'Cadastrar a sua chave Pix'}
      </LinkButton>
    </Card>
  )
}

// Na tela de uma pessoa sem conta, para quem administra: a chave informada, ou o convite para informar
export function MemberPixCard({ group, memberId, name }: { group: Group; memberId: string; name: string }) {
  const [key, setKey] = useState<PixKey | null | undefined>(undefined)

  useEffect(() => {
    let active = true
    pixApi.member(group.id, memberId).then(
      (loaded) => active && setKey(loaded ?? null),
      () => active && setKey(null),
    )
    return () => {
      active = false
    }
  }, [group.id, memberId])

  if (key === undefined) return null
  return (
    <Card className="flex flex-col gap-1 p-4">
      <span className="text-[15px] font-bold">Chave Pix</span>
      <span className="text-[13px] text-ink-2">
        {key
          ? `${key.masked}${key.informedById ? ` · informada por ${displayName(group, key.informedById)}` : ''}`
          : `${name} não tem conta. Se ${name} te passar a chave, quem deve paga pelo QR code.`}
      </span>
      <LinkButton size="sm" className="self-start" onClick={() => navigate(memberPixPath(group.id, memberId))}>
        {key ? 'Trocar ou apagar a chave' : `Adicionar a chave Pix de ${name}`}
      </LinkButton>
    </Card>
  )
}
