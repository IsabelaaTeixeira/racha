import { useEffect, useRef, useState } from 'react'
import { isStandalone } from './pwa/install.ts'
import { navigate, useLocation } from './router/router.ts'
import { DeleteAccountScreen, NameScreen, ProfileScreen, UnavailableScreen } from './screens/AccountScreens.tsx'
import { ExpenseFlowScreen, ExpenseScreen } from './screens/ExpenseScreens.tsx'
import { ClosedGroupsScreen, GroupScreen, HomeScreen, NewGroupScreen } from './screens/GroupScreens.tsx'
import { InstallScreen } from './screens/InstallScreen.tsx'
import { InviteScreen } from './screens/InviteScreen.tsx'
import { LandingScreen } from './screens/LandingScreen.tsx'
import { PrivacyScreen, TermsScreen } from './screens/LegalScreens.tsx'
import { PersonScreen, SettingsScreen } from './screens/PersonScreens.tsx'
import { PaymentScreen, PaymentsScreen, ReceiveScreen, SettleHelpScreen } from './screens/SettlementScreens.tsx'
import { OrderScreen } from './screens/TabScreens.tsx'
import { MemberPixScreen, OwnPixScreen, PayScreen } from './screens/PixScreens.tsx'
import { ViewScreen } from './screens/LinkScreens.tsx'
import { EmailSentScreen, EmailSignInScreen, LinkLandingScreen, SignInScreen } from './screens/SignInScreens.tsx'
import {
  isLegalPath,
  newGroupKind,
  normalizePath,
  parseExpensePath,
  parseGroupPath,
  parseNewExpensePath,
  parseMemberPixPath,
  parseOrderPath,
  parsePayPath,
  parseInvitePath,
  parsePaymentPath,
  parsePaymentsPath,
  parsePersonPath,
  parseReceivePath,
  parseSettingsPath,
  parseSettleHelpPath,
  parseTabClosePath,
  parseViewPath,
  redirectFor,
} from './routes.ts'
import { useSession } from './session/context.ts'
import { pendingInvite } from './session/pendingInvite.ts'
import { pendingDeletion } from './session/pendingDeletion.ts'
import { pendingPix } from './session/pendingPix.ts'
import { forgetPendingLogin, pendingLoginEmail } from './session/pendingLogin.ts'
import { SessionProvider } from './session/SessionProvider.tsx'
import { useTheme } from './theme/useTheme.ts'
import { EntryLoading } from './screens/EntryScreen.tsx'

// O que ficou no meio quando a pessoa foi entrar. Cada tela apaga o seu ao abrir:
// - excluir a conta e trocar a chave Pix, que pedem um login recente (a chave volta digitada);
// - o convite, com a escolha marcada (também para quem ainda não disse o nome).
function pendingPath(): string | null {
  if (pendingDeletion()) return '/perfil/excluir'
  if (pendingPix()) return '/perfil/pix'
  const invite = pendingInvite()
  return invite && `/c/${invite.token}`
}

function Routes() {
  const { session, retry } = useSession()
  const path = normalizePath(useLocation().pathname)
  const target = redirectFor(session, path, isStandalone())
  // A privacidade e os termos ficam onde estão: nenhum retorno abaixo tira a pessoa deles
  const legal = isLegalPath(path)

  useEffect(() => {
    if (target) navigate(target, { replace: true })
  }, [target])

  // O app reabriu no meio de um login pelo e-mail (o iPhone pode fechar o app instalado
  // enquanto a pessoa lê o e-mail): volta uma vez para o campo do código. Só na abertura,
  // para quem voltar à tela de entrar de propósito (ex.: para usar o Google) poder ficar nela.
  // No navegador, quem não entrou começa na página inicial, que também volta para o código.
  const [resumeEmail] = useState(pendingLoginEmail)
  const resumeChecked = useRef(false)
  useEffect(() => {
    if (session.status === 'authenticated') forgetPendingLogin()
    // Espera a sessão responder e o redirecionamento acima (ex.: de / para /entrar) acontecer
    if (resumeChecked.current || !resumeEmail || target || legal) return
    if (session.status === 'loading' || session.status === 'unavailable') return
    resumeChecked.current = true
    if (session.status === 'anonymous' && (path === '/entrar' || path === '/')) {
      navigate('/entrar/email/enviado', { replace: true, state: { email: resumeEmail } })
    }
  }, [resumeEmail, target, legal, session.status, path])

  // De volta de um login que começou no meio de outra coisa: uma vez por login, volta para lá.
  // Olha o que ficou guardado só depois de a pessoa entrar, e não na abertura do app: com o
  // código do e-mail, tudo acontece na mesma página, sem recarregar.
  const returnChecked = useRef(false)
  useEffect(() => {
    if (session.status === 'anonymous') returnChecked.current = false
    if (returnChecked.current || target || legal || session.status !== 'authenticated') return
    returnChecked.current = true
    const pending = pendingPath()
    if (pending && pending !== path) navigate(pending, { replace: true })
  }, [target, legal, session.status, path])

  // Abrem até enquanto a sessão carrega ou com a API fora do ar: são só texto
  if (path === '/privacidade') return <PrivacyScreen />
  if (path === '/termos') return <TermsScreen />
  if (session.status === 'loading' || target) return <EntryLoading />
  if (session.status === 'unavailable') return <UnavailableScreen onRetry={retry} />

  const inviteToken = parseInvitePath(path)
  if (inviteToken) return <InviteScreen key={inviteToken} token={inviteToken} />
  const viewToken = parseViewPath(path)
  if (viewToken) return <ViewScreen key={viewToken} token={viewToken} />
  const personRoute = parsePersonPath(path)
  if (personRoute) return <PersonScreen key={path} id={personRoute.id} memberId={personRoute.memberId} />
  const settingsId = parseSettingsPath(path)
  if (settingsId) return <SettingsScreen key={settingsId} id={settingsId} />
  const helpId = parseSettleHelpPath(path)
  if (helpId) return <SettleHelpScreen key={helpId} id={helpId} />
  const paymentsId = parsePaymentsPath(path)
  if (paymentsId) return <PaymentsScreen key={paymentsId} id={paymentsId} />
  const paymentRoute = parsePaymentPath(path)
  if (paymentRoute) return <PaymentScreen key={path} id={paymentRoute.id} paymentId={paymentRoute.paymentId} />
  const payRoute = parsePayPath(path)
  if (payRoute) return <PayScreen key={path} id={payRoute.id} from={payRoute.from} to={payRoute.to} />
  const memberPixRoute = parseMemberPixPath(path)
  if (memberPixRoute) return <MemberPixScreen key={path} id={memberPixRoute.id} memberId={memberPixRoute.memberId} />
  const orderRoute = parseOrderPath(path)
  if (orderRoute) return <OrderScreen key={path} id={orderRoute.id} orderId={orderRoute.orderId} />
  const tabCloseId = parseTabClosePath(path)
  if (tabCloseId) return <ExpenseFlowScreen key={path} id={tabCloseId} fromTab />
  const receiveRoute = parseReceivePath(path)
  if (receiveRoute) return <ReceiveScreen key={path} id={receiveRoute.id} from={receiveRoute.from} to={receiveRoute.to} />
  const newExpenseGroup = parseNewExpensePath(path)
  if (newExpenseGroup) return <ExpenseFlowScreen key={path} id={newExpenseGroup} />
  const expenseRoute = parseExpensePath(path)
  if (expenseRoute?.edit) return <ExpenseFlowScreen key={path} id={expenseRoute.id} expenseId={expenseRoute.expenseId} />
  if (expenseRoute) return <ExpenseScreen key={path} id={expenseRoute.id} expenseId={expenseRoute.expenseId} />
  const groupRoute = parseGroupPath(path)
  if (groupRoute) return <GroupScreen key={groupRoute.id} id={groupRoute.id} tab={groupRoute.tab} />
  const newKind = newGroupKind(path)
  if (newKind) return <NewGroupScreen key={newKind} kind={newKind} />

  switch (path) {
    case '/entrar':
      return <SignInScreen />
    case '/entrar/email':
      return <EmailSignInScreen />
    case '/entrar/email/enviado':
      return <EmailSentScreen />
    case '/entrar/link':
      return <LinkLandingScreen />
    case '/encerrados':
      return <ClosedGroupsScreen />
    case '/perfil':
      return <ProfileScreen />
    case '/perfil/nome':
      return <NameScreen />
    case '/perfil/instalar':
      return <InstallScreen />
    case '/perfil/pix':
      return <OwnPixScreen />
    case '/perfil/excluir':
      return <DeleteAccountScreen />
    default:
      // Quem não entrou só chega aqui em / no navegador (redirectFor manda o resto para /entrar)
      return session.status === 'anonymous' ? <LandingScreen /> : <HomeScreen />
  }
}

export default function App() {
  useTheme()
  return (
    <SessionProvider>
      <Routes />
    </SessionProvider>
  )
}
