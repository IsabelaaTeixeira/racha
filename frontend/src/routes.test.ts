import { describe, expect, it } from 'vitest'
import {
  expensePath,
  groupPath,
  newExpensePath,
  newGroupKind,
  normalizePath,
  parseExpensePath,
  parseGroupPath,
  memberPixPath,
  orderPath,
  parseMemberPixPath,
  parsePayPath,
  parseViewPath,
  payPath,
  parseNewExpensePath,
  parseOrderPath,
  parseTabClosePath,
  tabClosePath,
  parsePaymentPath,
  parsePaymentsPath,
  parseReceivePath,
  parseSettleHelpPath,
  paymentPath,
  paymentsPath,
  receivePath,
  redirectFor,
  settleHelpPath,
} from './routes.ts'
import type { SessionState } from './session/context.ts'

const ID = '0193f0b2-0000-7000-8000-0000000000b1'
const anonymous: SessionState = { status: 'anonymous' }
const named: SessionState = { status: 'authenticated', user: { id: '1', email: 'lia@exemplo.com', name: 'Lia' } }
const unnamed: SessionState = { status: 'authenticated', user: { id: '1', email: 'lia@exemplo.com', name: null } }

describe('para onde cada pessoa vai', () => {
  it.each([
    [anonymous, '/', null],
    [anonymous, '/perfil', '/entrar'],
    [anonymous, '/entrar/email', null],
    [anonymous, '/entrar/link', null],
    [named, '/entrar', '/'],
    [named, '/qualquer-coisa', '/'],
    [named, '/perfil', null],
    [named, '/perfil/instalar', null],
    [named, '/novo/rapido', null],
    [named, `/rachas/${ID}/pessoas`, null],
    [named, `/rachas/${ID}/outra-coisa`, '/'],
    [named, '/rachas/nao-e-um-id', '/'],
    [anonymous, `/rachas/${ID}`, '/entrar'],
    [anonymous, '/c/convite-do-bar-do-ze-1', null],
    [unnamed, '/c/convite-do-bar-do-ze-1', null],
    [named, '/c/curto', '/'],
    [named, `/rachas/${ID}/pessoas/${ID}`, null],
    [named, `/rachas/${ID}/configuracoes`, null],
    [named, `/rachas/${ID}/pessoas/nao-e-id`, '/'],
    [anonymous, '/perfil/instalar', '/entrar'],
    [named, '/entrar/link', null],
    [unnamed, '/', '/perfil/nome'],
    [unnamed, '/perfil', '/perfil/nome'],
    [unnamed, '/perfil/nome', null],
  ] as const)('%o em %s vai para %s', (session, path, expected) => {
    expect(redirectFor(session, path)).toBe(expected)
  })

  it('no app instalado, quem não entrou abre direto na tela de entrar', () => {
    expect(redirectFor(anonymous, '/', true)).toBe('/entrar')
    expect(redirectFor(anonymous, '/perfil', true)).toBe('/entrar')
    expect(redirectFor(named, '/', true)).toBeNull()
  })

  it('a privacidade e os termos abrem para todos, até para quem ainda não disse o nome', () => {
    for (const path of ['/privacidade', '/termos']) {
      for (const session of [anonymous, named, unnamed]) expect(redirectFor(session, path)).toBeNull()
      expect(redirectFor(anonymous, path, true)).toBeNull()
    }
  })

  it('enquanto carrega, ninguém é mandado para lugar nenhum', () => {
    expect(redirectFor({ status: 'loading' }, '/perfil')).toBeNull()
  })

  it('ignora a barra no fim do endereço', () => {
    expect(normalizePath('/perfil/')).toBe('/perfil')
    expect(normalizePath('/')).toBe('/')
  })
})

describe('os endereços dos rachas', () => {
  it('o racha novo diz o tipo pelo endereço', () => {
    expect(newGroupKind('/novo/rapido')).toBe('quick')
    expect(newGroupKind('/novo/fixo')).toBe('ongoing')
    expect(newGroupKind('/novo/outro')).toBeNull()
  })

  it('a tela do racha tem o resumo no endereço curto e as outras abas no fim', () => {
    expect(parseGroupPath(`/rachas/${ID}`)).toEqual({ id: ID, tab: 'resumo' })
    expect(parseGroupPath(`/rachas/${ID}/historico`)).toEqual({ id: ID, tab: 'historico' })
    expect(groupPath(ID)).toBe(`/rachas/${ID}`)
    expect(groupPath(ID, 'pessoas')).toBe(`/rachas/${ID}/pessoas`)
  })

  it('as contas: a nova, uma conta e a edição, e quem entrou pode abrir todas', () => {
    const EXPENSE = '0193f0b2-0000-7000-8000-0000000000c1'
    expect(parseNewExpensePath(newExpensePath(ID))).toBe(ID)
    expect(parseExpensePath(expensePath(ID, EXPENSE))).toEqual({ id: ID, expenseId: EXPENSE, edit: false })
    expect(parseExpensePath(expensePath(ID, EXPENSE, true))).toEqual({ id: ID, expenseId: EXPENSE, edit: true })
    expect(parseExpensePath(`/rachas/${ID}/contas/nova`)).toBeNull()
    expect(parseExpensePath(`/rachas/${ID}/contas/nao-e-um-id`)).toBeNull()
    for (const path of [newExpensePath(ID), expensePath(ID, EXPENSE), expensePath(ID, EXPENSE, true)]) {
      expect(redirectFor(named, path)).toBeNull()
      expect(redirectFor(anonymous, path)).toBe('/entrar')
    }
  })

  it('o acerto: os pagamentos, um pagamento, o "Recebi" de uma dívida, as perguntas e os encerrados', () => {
    const PAYMENT = '0193f0b2-0000-7000-8000-0000000000d1'
    const FROM = '0193f0b2-0000-7000-8000-00000000a002'
    const TO = '0193f0b2-0000-7000-8000-00000000a001'
    expect(parsePaymentsPath(paymentsPath(ID))).toBe(ID)
    expect(parsePaymentPath(paymentPath(ID, PAYMENT))).toEqual({ id: ID, paymentId: PAYMENT })
    expect(parseReceivePath(receivePath(ID, FROM, TO))).toEqual({ id: ID, from: FROM, to: TO })
    expect(parsePaymentPath(`/rachas/${ID}/pagamentos/novo`)).toBeNull()
    expect(parseSettleHelpPath(settleHelpPath(ID))).toBe(ID)
    for (const path of [paymentsPath(ID), paymentPath(ID, PAYMENT), receivePath(ID, FROM, TO), settleHelpPath(ID), '/encerrados']) {
      expect(redirectFor(named, path)).toBeNull()
      expect(redirectFor(anonymous, path)).toBe('/entrar')
    }
  })

  it('o link de consulta abre para todos, até para quem não entrou', () => {
    const TOKEN = 'codigo-do-link-1234567'
    expect(parseViewPath(`/r/${TOKEN}`)).toBe(TOKEN)
    expect(parseViewPath('/r/curto')).toBeNull()
    expect(redirectFor(anonymous, `/r/${TOKEN}`)).toBeNull()
    expect(redirectFor(named, `/r/${TOKEN}`)).toBeNull()
  })

  it('o Pix: pagar ou mostrar o Pix de uma dívida, a chave de quem não tem conta e a sua chave', () => {
    const FROM = '0193f0b2-0000-7000-8000-00000000a002'
    const TO = '0193f0b2-0000-7000-8000-00000000a001'
    expect(parsePayPath(payPath(ID, FROM, TO))).toEqual({ id: ID, from: FROM, to: TO })
    expect(parseMemberPixPath(memberPixPath(ID, FROM))).toEqual({ id: ID, memberId: FROM })
    for (const path of [payPath(ID, FROM, TO), memberPixPath(ID, FROM), '/perfil/pix']) {
      expect(redirectFor(named, path)).toBeNull()
      expect(redirectFor(anonymous, path)).toBe('/entrar')
    }
  })

  it('a comanda: anotar, mudar um pedido e fechar a conta', () => {
    const ORDER = '0193f0b2-0000-7000-8000-0000000000f1'
    expect(parseOrderPath(orderPath(ID))).toEqual({ id: ID, orderId: null })
    expect(parseOrderPath(orderPath(ID, ORDER))).toEqual({ id: ID, orderId: ORDER })
    expect(parseOrderPath(tabClosePath(ID))).toBeNull()
    expect(parseTabClosePath(tabClosePath(ID))).toBe(ID)
    for (const path of [orderPath(ID), orderPath(ID, ORDER), tabClosePath(ID)]) {
      expect(redirectFor(named, path)).toBeNull()
      expect(redirectFor(anonymous, path)).toBe('/entrar')
    }
  })
})
