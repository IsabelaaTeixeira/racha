import { useId, useState, type FormEvent } from 'react'
import { NAME_MAX_LENGTH } from '../api/accounts.ts'
import { ApiError } from '../api/client.ts'
import { cleanName, duplicateNameMessage, groupsApi, nameKey, type Group, type Member } from '../api/groups.ts'
import { settlementApi, type Settlement } from '../api/settlement.ts'
import {
  Badge,
  Button,
  Card,
  CheckCard,
  ConfirmBox,
  ErrorText,
  Heading,
  HelpText,
  Label,
  LinkButton,
  SmallButton,
  Switch,
  TextField,
} from '../components/ui/index.ts'
import { noticeState } from '../expenses/notice.ts'
import { useGroup } from '../groups/useGroup.ts'
import { useSettlement } from '../groups/useSettlement.ts'
import { formatMoney } from '../money.ts'
import { navigate } from '../router/router.ts'
import { groupPath, settleHelpPath } from '../routes.ts'
import { LinkCard } from './LinkScreens.tsx'
import { MemberPixCard } from './PixScreens.tsx'
import { BackHeader, Screen, ScreenLoading } from './Screen.tsx'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// Quando o racha não abre (não existe, ou a pessoa não está mais nele)
function Unavailable({ message }: { message: string }) {
  return (
    <Screen
      art="empty"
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
  if (!group) return <ScreenLoading />

  const member = group.members.find((m) => m.id === memberId)
  if (!member) {
    return (
      <Screen
        art={group.kind}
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
    <Screen art={group.kind} header={<BackHeader title={group.name} backTo={backTo} />}>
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
      {/* A chave Pix de quem não tem conta, só para quem administra (M5) */}
      {youAreAdmin && !member.hasAccount && <MemberPixCard group={group} memberId={member.id} name={member.name} />}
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
  // Quem sai ainda conhece o convite e o link de consulta: o admin decide se troca os dois
  const [replaceLinks, setReplaceLinks] = useState(false)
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
      await groupsApi.removeMember(group.id, member.id, replaceLinks)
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
              ? `${member.name} perde o acesso ao racha. O nome continua aqui, sem conta.`
              : 'O nome sai da lista do racha.'}
          </p>
          {member.hasAccount && (
            <>
              <CheckCard checked={replaceLinks} onChange={setReplaceLinks}>
                Trocar o convite e o link de consulta
              </CheckCard>
              <HelpText className="text-[13px]">
                {replaceLinks
                  ? 'Os antigos param de funcionar pra todo mundo. Mande os novos pra quem não tem conta.'
                  : `Sem trocar, ${member.name} ainda pode voltar pelo convite e ver as contas pelo link de consulta.`}
              </HelpText>
            </>
          )}
          <Button variant="danger" disabled={busy} onClick={remove}>
            Sim, tirar
          </Button>
          <LinkButton
            size="sm"
            className="self-center"
            onClick={() => {
              setConfirming(false)
              setReplaceLinks(false)
            }}
          >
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

// A engrenagem do racha: a simplificação das dívidas (com as perguntas do acerto), encerrar o
// Racha rápido com pendência, sair e apagar, e o link de consulta (M5). Os lembretes (M6) entram
// no marco deles, sem botão sem destino.
export function SettingsScreen({ id }: { id: string }) {
  const { group, error } = useGroup(id)
  const { settlement, error: settlementError, reload } = useSettlement(id)
  const [confirmingClose, setConfirmingClose] = useState(false)
  const [confirmingLeave, setConfirmingLeave] = useState(false)
  const [confirmingDelete, setConfirmingDelete] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  const loadError = error ?? settlementError
  if (loadError) return <Unavailable message={loadError} />
  if (!group || !settlement) return <ScreenLoading />
  const current = group
  const isAdmin = current.members.some((m) => m.id === current.you && m.isAdmin)
  // Apagar o racha só vale quando ninguém deve nada (decisão do M2)
  const hasDebts = settlement.debts.length > 0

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

  async function close() {
    setBusy(true)
    setFailure(null)
    try {
      await settlementApi.close(current.id)
      navigate(groupPath(current.id), { replace: true, state: noticeState({ text: 'Racha encerrado com pendência.' }) })
    } catch (caught) {
      setFailure(messageOf(caught))
      setBusy(false)
    }
  }

  return (
    <Screen art={current.kind} header={<BackHeader title={current.name} backTo={groupPath(current.id)} />}>
      <Heading>Configurações</Heading>
      <SimplifyCard id={current.id} settlement={settlement} onChanged={reload} />
      <LinkCard id={current.id} />
      {settlement.canClose &&
        (confirmingClose ? (
          <ConfirmBox>
            <p className="m-0 text-[15px] font-bold">Encerrar o racha com {formatMoney(settlement.pending)} pendente?</p>
            <p className="m-0 text-sm">
              O racha vai para os encerrados, no início. Quem ainda deve continua aparecendo no Resumo, e dá pra marcar o
              que for pago depois.
            </p>
            <Button variant="danger" disabled={busy} onClick={close}>
              Encerrar mesmo assim
            </Button>
            <LinkButton size="sm" className="self-center" onClick={() => setConfirmingClose(false)}>
              Cancelar
            </LinkButton>
          </ConfirmBox>
        ) : (
          <Button variant="light" onClick={() => setConfirmingClose(true)}>
            Encerrar o racha
          </Button>
        ))}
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
        (hasDebts ? (
          <HelpText>Ainda tem gente devendo. Dá pra apagar o racha quando tudo estiver pago.</HelpText>
        ) : confirmingDelete ? (
          <ConfirmBox>
            <p className="m-0 text-[15px] font-bold">Apagar o racha {current.name} para todo mundo?</p>
            <p className="m-0 text-sm">O racha, as contas, os pagamentos e o histórico somem, e não dá pra desfazer.</p>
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

// "Simplificar dívidas" (só admin muda; escolha de 03/12/2026: para os outros, a chave aparece
// travada, com o aviso) e as perguntas frequentes do acerto, logo abaixo
function SimplifyCard({ id, settlement, onChanged }: { id: string; settlement: Settlement; onChanged: () => void }) {
  const labelId = useId()
  // A chave muda na hora; se a API recusar, volta ao que era
  const [checked, setChecked] = useState<boolean | null>(null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  async function change(next: boolean) {
    setChecked(next)
    setBusy(true)
    setFailure(null)
    try {
      await settlementApi.setSimplify(id, next)
      onChanged()
    } catch (caught) {
      setChecked(null)
      setFailure(messageOf(caught))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Card className="flex flex-col gap-2 px-3.5 py-3">
      <div className="flex items-center gap-2">
        <span className="flex flex-grow flex-col gap-0.5">
          <span id={labelId} className="text-[15px] font-bold">
            Simplificar dívidas
          </span>
          <span className="text-[13px] text-ink-2">
            Menos Pix: o Racha junta as dívidas do grupo e cada pessoa faz o mínimo de transferências.
          </span>
        </span>
        <Switch
          checked={checked ?? settlement.simplifyDebts}
          onChange={change}
          labelledBy={labelId}
          disabled={!settlement.canChangeSimplify || busy}
        />
      </div>
      {!settlement.canChangeSimplify && <HelpText className="text-[13px]">Só quem administra o racha muda isso.</HelpText>}
      {failure && <ErrorText role="alert">{failure}</ErrorText>}
      <LinkButton size="sm" className="self-start" onClick={() => navigate(settleHelpPath(id))}>
        Como funciona o acerto?
      </LinkButton>
    </Card>
  )
}
