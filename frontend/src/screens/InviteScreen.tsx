import { useEffect, useId, useState } from 'react'
import { accountsApi, NAME_MAX_LENGTH, type Providers } from '../api/accounts.ts'
import { ApiError, isNotFound } from '../api/client.ts'
import { cleanName, invitesApi, type InviteChoice, type InvitePreview } from '../api/groups.ts'
import { Button, ErrorText, Heading, HelpText, Label, OptionCard, TextField } from '../components/ui/index.ts'
import { navigate } from '../router/router.ts'
import { groupPath } from '../routes.ts'
import { useSession } from '../session/context.ts'
import { forgetPendingInvite, pendingInvite, rememberPendingInvite } from '../session/pendingInvite.ts'
import { EntryBrand, EntryLoading, EntryScreen } from './EntryScreen.tsx'

// "Não estou na lista": entrar como pessoa nova, com o nome digitado
const NEW_PERSON = '__nova'

function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Algo deu errado. Tente de novo.'
}

// A página do link de convite (tela 13 do protótipo). Abre para quem não entrou também: a pessoa
// escolhe o nome primeiro, entra (com o Google ou pelo e-mail) e volta aqui com a escolha marcada.
export function InviteScreen({ token }: { token: string }) {
  const { session } = useSession()
  const signedIn = session.status === 'authenticated'
  const id = useId()
  // A escolha feita antes de entrar na conta, se a pessoa está voltando do login
  const [resumed] = useState(() => {
    const pending = pendingInvite()
    return pending?.token === token ? pending.choice : null
  })
  const [preview, setPreview] = useState<InvitePreview | null>(null)
  const [loadError, setLoadError] = useState<{ message: string; gone: boolean } | null>(null)
  const [attempt, setAttempt] = useState(0)
  const [providers, setProviders] = useState<Providers | null>(null)
  const [choice, setChoice] = useState<string | null>(
    resumed === null ? null : 'memberId' in resumed ? resumed.memberId : NEW_PERSON,
  )
  const [newName, setNewName] = useState(() =>
    resumed && 'name' in resumed ? resumed.name : session.status === 'authenticated' ? (session.user.name ?? '') : '',
  )
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // De volta ao convite, o pedido guardado já cumpriu o papel
  useEffect(() => {
    forgetPendingInvite()
  }, [])

  // Recarrega ao entrar na conta: quem já está no racha vê o atalho para ele
  useEffect(() => {
    let active = true
    invitesApi.preview(token).then(
      (loaded) => active && setPreview(loaded),
      (failure: unknown) => active && setLoadError({ message: messageOf(failure), gone: isNotFound(failure) }),
    )
    return () => {
      active = false
    }
  }, [token, signedIn, attempt])

  useEffect(() => {
    if (signedIn) return
    let active = true
    accountsApi.providers().then(
      (loaded) => active && setProviders(loaded),
      () => active && setProviders({ google: false }),
    )
    return () => {
      active = false
    }
  }, [signedIn])

  function retry() {
    setLoadError(null)
    setAttempt((n) => n + 1)
  }

  if (loadError) {
    return (
      <EntryScreen
        theme="invite"
        header={<EntryBrand />}
        footer={
          <>
            {!loadError.gone && <Button onClick={retry}>Tentar de novo</Button>}
            <Button variant={loadError.gone ? 'primary' : 'light'} onClick={() => navigate('/')}>
              Ir para o início
            </Button>
          </>
        }
      >
        <Heading>{loadError.gone ? 'Esse convite não vale mais' : 'Não deu pra abrir o convite'}</Heading>
        <HelpText>{loadError.message}</HelpText>
      </EntryScreen>
    )
  }
  if (!preview) return <EntryLoading />

  if (preview.groupId) {
    const groupId = preview.groupId
    return (
      <EntryScreen
        theme="invite"
        header={<EntryBrand />}
        footer={<Button onClick={() => navigate(groupPath(groupId), { replace: true })}>Abrir o racha</Button>}
      >
        <Heading>Você já está nesse racha</Heading>
        <HelpText>
          O {preview.name} já aparece no seu início. É só abrir e acompanhar quanto você deve e quanto tem pra receber.
        </HelpText>
      </EntryScreen>
    )
  }

  const selected: InviteChoice | null =
    choice === null ? null : choice === NEW_PERSON ? { name: cleanName(newName) } : { memberId: choice }
  const valid = selected !== null && ('memberId' in selected || selected.name !== '')

  async function join() {
    if (!selected || !valid || busy) return
    setBusy(true)
    setError(null)
    try {
      const { groupId } = await invitesApi.join(token, selected)
      navigate(groupPath(groupId), { replace: true })
    } catch (failure) {
      setError(messageOf(failure))
      setBusy(false)
    }
  }

  // Sem conta conectada: guarda a escolha, entra e volta aqui (App.tsx traz de volta)
  function signInThen(start: () => void) {
    if (!valid) return
    rememberPendingInvite(token, selected)
    start()
  }

  const footer = signedIn ? (
    <>
      {error && <ErrorText role="alert">{error}</ErrorText>}
      <Button onClick={join} disabled={!valid || busy}>
        Entrar no racha
      </Button>
    </>
  ) : providers === null ? null : (
    <>
      {providers.google && (
        <Button onClick={() => signInThen(() => window.location.assign('/api/auth/google'))} disabled={!valid}>
          Entrar com Google e acompanhar
        </Button>
      )}
      <Button
        variant={providers.google ? 'light' : 'primary'}
        onClick={() => signInThen(() => navigate('/entrar/email'))}
        disabled={!valid}
      >
        Receber link no e-mail
      </Button>
    </>
  )

  return (
    <EntryScreen theme="invite" header={<EntryBrand />} footer={footer}>
      <div className="flex flex-col gap-1">
        <Heading>Te chamaram pro racha {preview.name}</Heading>
        <HelpText>
          Escolhe o seu nome pra acompanhar quanto você deve e quanto tem pra receber. Se você ainda não tem conta, ela
          é criada na hora.
        </HelpText>
      </div>
      <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
        <legend className="m-0 p-0 pb-2.5 font-display text-lg font-extrabold">Qual desses é você?</legend>
        {preview.people.map((person) => (
          <OptionCard key={person.id} name={`${id}-quem`} value={person.id} checked={choice === person.id} onChange={setChoice}>
            {person.name}
          </OptionCard>
        ))}
        <OptionCard name={`${id}-quem`} value={NEW_PERSON} checked={choice === NEW_PERSON} onChange={setChoice}>
          Não estou na lista
        </OptionCard>
      </fieldset>
      {choice === NEW_PERSON && (
        <div className="flex flex-col gap-2">
          <Label htmlFor={`${id}-nome`}>Seu nome</Label>
          <TextField
            id={`${id}-nome`}
            size="sm"
            autoComplete="given-name"
            maxLength={NAME_MAX_LENGTH}
            value={newName}
            onChange={(event) => setNewName(event.target.value)}
          />
        </div>
      )}
      {preview.people.length === 0 && (
        <HelpText>Todo mundo da lista já tem conta. Se você não está nela, escolhe "Não estou na lista".</HelpText>
      )}
    </EntryScreen>
  )
}
