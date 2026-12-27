import { describe, expect, it } from 'vitest'
import type { Group, HistoryEntry } from '../api/groups.ts'
import { agoLabel, dayLabel, describeEvent, momentLabel } from './history.ts'

const GROUP: Group = {
  id: 'g',
  name: 'Bar do Zé',
  kind: 'quick',
  createdAt: '2026-11-20T21:00:00Z',
  you: 'lia',
  members: [
    { id: 'lia', name: 'Lia', hasAccount: true, isAdmin: true },
    { id: 'bia', name: 'Bia', hasAccount: true, isAdmin: false },
    { id: 'aline', name: 'Aline', hasAccount: false, isAdmin: false },
  ],
}

const entry = (actorId: string | null, type: string, data: Record<string, unknown> = {}): HistoryEntry => ({
  id: 'e',
  at: '2026-11-20T21:00:00Z',
  actorId,
  type,
  data,
})

describe('o texto de cada linha do histórico', () => {
  it.each([
    [entry('lia', 'created'), 'Você criou o racha.'],
    [entry('bia', 'created'), 'Bia criou o racha.'],
    [entry('bia', 'member_added', { name: 'Carla' }), 'Bia adicionou Carla.'],
    [entry('lia', 'member_renamed', { memberId: 'aline', from: 'Anna', to: 'Aline' }), 'Você corrigiu o nome de Anna para Aline.'],
    [entry('lia', 'member_renamed', { memberId: 'lia', from: 'Lia', to: 'Lia M.' }), 'Você mudou o seu nome no racha para Lia M.'],
    [entry('bia', 'member_renamed', { memberId: 'bia', from: 'Beatriz', to: 'Bia' }), 'Beatriz mudou o nome no racha para Bia.'],
    [entry('saiu', 'member_added', { name: 'Carla' }), 'Alguém adicionou Carla.'],
    [entry('lia', 'invite_renewed'), 'Você gerou um link de convite novo. O antigo parou de funcionar.'],
    [entry('aline', 'member_claimed', { memberId: 'aline', name: 'Aline', account: 'Diego' }), 'Diego entrou pelo convite e assumiu o nome Aline.'],
    [entry('aline', 'member_claimed', { memberId: 'aline', name: 'Aline', account: 'aline' }), 'Aline entrou pelo convite e assumiu o próprio nome.'],
    [entry('lia', 'member_claimed', { memberId: 'lia', name: 'Lia', account: 'Lia' }), 'Você entrou pelo convite e assumiu o nome Lia.'],
    [entry('bia', 'member_joined', { memberId: 'bia', name: 'Bia' }), 'Bia entrou pelo convite.'],
    [entry('lia', 'admin_granted', { memberId: 'bia', name: 'Bia' }), 'Você tornou Bia admin.'],
    [entry('bia', 'admin_granted', { memberId: 'lia', name: 'Lia' }), 'Bia tornou você admin.'],
    [entry('lia', 'admin_granted', { memberId: 'bia', name: 'Bia', automatic: true }), 'Bia virou admin.'],
    [entry('bia', 'admin_left', { memberId: 'bia' }), 'Bia deixou de ser admin.'],
    [entry('lia', 'member_removed', { memberId: 'aline', name: 'Aline', account: 'Diego' }), 'Você tirou Diego do racha. O nome Aline continua, sem conta.'],
    [entry('lia', 'member_removed', { memberId: 'bia', name: 'Bia', account: 'Bia' }), 'Você tirou Bia do racha. O nome continua, sem conta.'],
    [entry('lia', 'member_deleted', { memberId: 'x', name: 'Bruno' }), 'Você tirou Bruno do racha.'],
    [entry('bia', 'member_left', { memberId: 'bia', name: 'Bia' }), 'Bia saiu do racha.'],
    [entry('bia', 'expense_added', { expenseId: 'x', description: 'Pizza', total: 8000, payers: ['Bia'] }), 'Bia lançou Pizza (R$ 80,00).'],
    [entry('lia', 'expense_deleted', { expenseId: 'x', description: 'Pizza', total: 8000 }), 'Você apagou Pizza (R$ 80,00).'],
    [
      entry('bia', 'expense_changed', { expenseId: 'x', description: 'Pousada', changes: [{ field: 'total', from: 120000, to: 125000 }] }),
      'Bia mudou Pousada: R$ 1.200,00 → R$ 1.250,00.',
    ],
    [
      entry('lia', 'expense_changed', {
        description: 'Mercado',
        changes: [
          { field: 'description', from: 'Mercado', to: 'Feira' },
          { field: 'date', from: '2026-11-18', to: '2026-11-17' },
          { field: 'serviceFee', from: 0, to: 1000 },
          { field: 'split', from: 'equal', to: 'shares' },
          { field: 'payment', method: 'several', payers: ['Aline', 'Bia'] },
        ],
      }),
      'Você mudou Mercado: agora se chama Feira; agora é de 17/11; agora com taxa de 10%; agora por partes; agora pago por Aline e Bia.',
    ],
    [
      entry('bia', 'expense_changed', {
        description: 'Uber',
        changes: [
          { field: 'serviceFee', from: 1000, to: 0 },
          { field: 'split', from: 'equal', to: 'equal' },
          { field: 'payment', method: 'each', payers: ['Aline', 'Bia'] },
        ],
      }),
      'Bia mudou Uber: agora sem taxa; a divisão mudou; agora cada um pagou a sua parte.',
    ],
    [entry('bia', 'expense_changed', { description: 'Uber', changes: [{ field: 'algo-novo' }] }), 'Bia mudou Uber.'],
    [entry('lia', 'expense_undone', { description: 'Pizza', undone: 'added' }), 'Você desfez o lançamento de Pizza.'],
    [entry('lia', 'expense_undone', { description: 'Pizza', undone: 'deleted' }), 'Você desfez: Pizza voltou.'],
    [entry('bia', 'expense_undone', { description: 'Pousada', undone: 'changed' }), 'Bia desfez a mudança em Pousada.'],
    // O acerto: quem recebe marca; um admin marca no lugar de quem não tem conta (aparece o "pra")
    [entry('bia', 'payment_recorded', { fromId: 'aline', from: 'Aline', toId: 'bia', to: 'Bia', amount: 6600 }), 'Bia marcou que Aline pagou R$ 66,00.'],
    [entry('bia', 'payment_recorded', { fromId: 'lia', from: 'Lia', toId: 'bia', to: 'Bia', amount: 3000 }), 'Bia marcou que você pagou R$ 30,00.'],
    [entry('lia', 'payment_recorded', { fromId: 'bia', from: 'Bia', toId: 'aline', to: 'Aline', amount: 1500 }), 'Você marcou que Bia pagou R$ 15,00 pra Aline.'],
    [entry('lia', 'payment_deleted', { fromId: 'bia', from: 'Bia', toId: 'lia', to: 'Lia', amount: 6600 }), 'Você apagou o pagamento de Bia (R$ 66,00).'],
    [entry('bia', 'payment_deleted', { fromId: 'lia', from: 'Lia', toId: 'bia', to: 'Bia', amount: 6600 }), 'Bia apagou o seu pagamento (R$ 66,00).'],
    [entry('lia', 'payment_deleted', { fromId: 'bia', from: 'Bia', toId: 'aline', to: 'Aline', amount: 1500 }), 'Você apagou o pagamento de Bia pra Aline (R$ 15,00).'],
    [
      entry('lia', 'payment_undone', { fromId: 'bia', from: 'Bia', toId: 'lia', to: 'Lia', amount: 6600, undone: 'added' }),
      'Você desfez a marcação do pagamento de Bia (R$ 66,00).',
    ],
    [
      entry('lia', 'payment_undone', { fromId: 'bia', from: 'Bia', toId: 'lia', to: 'Lia', amount: 6600, undone: 'deleted' }),
      'Você desfez: o pagamento de Bia (R$ 66,00) voltou.',
    ],
    [entry('lia', 'simplify_changed', { enabled: false }), 'Você desligou a simplificação das dívidas.'],
    [entry('bia', 'simplify_changed', { enabled: true }), 'Bia ligou a simplificação das dívidas.'],
    [entry('lia', 'closed', { pending: 3000 }), 'Você encerrou o racha com R$ 30,00 pendente.'],
    // O Pix e o link de consulta (M5)
    [entry('lia', 'pix_informed', { memberId: 'aline', name: 'Aline' }), 'Você informou a chave Pix de Aline.'],
    [entry('bia', 'pix_removed', { memberId: 'aline', name: 'Aline' }), 'Bia apagou a chave Pix de Aline.'],
    [entry('lia', 'link_toggled', { enabled: false }), 'Você desligou o link de consulta.'],
    [entry('lia', 'link_toggled', { enabled: true }), 'Você ligou o link de consulta.'],
    [entry('bia', 'link_renewed'), 'Bia renovou o link de consulta por mais 30 dias.'],
    [entry('lia', 'link_replaced'), 'Você gerou um link de consulta novo. O antigo parou de funcionar.'],
    // A comanda aberta
    [entry('bia', 'tab_opened'), 'Bia abriu a comanda.'],
    [entry('bia', 'order_added', { description: 'Balde', amount: 4500 }), 'Bia anotou Balde (R$ 45,00).'],
    [entry('lia', 'order_added', { description: null, amount: 800 }), 'Você anotou um pedido (R$ 8,00).'],
    [
      entry('bia', 'order_changed', { description: 'Balde', changes: [{ field: 'amount', from: 4500, to: 5000 }] }),
      'Bia mudou Balde: R$ 45,00 → R$ 50,00.',
    ],
    [
      entry('lia', 'order_changed', {
        description: 'Balde',
        changes: [
          { field: 'description', from: 'Balde', to: 'Balde grande' },
          { field: 'consumers', to: ['Aline', 'Bia'] },
        ],
      }),
      'Você mudou Balde: agora se chama Balde grande; agora de Aline e Bia.',
    ],
    [entry('bia', 'order_removed', { description: 'Água', amount: 800 }), 'Bia tirou Água da comanda (R$ 8,00).'],
    [entry('lia', 'order_undone', { description: 'Balde', undone: 'added' }), 'Você desfez a anotação de Balde.'],
    [entry('lia', 'order_undone', { description: 'Água', undone: 'deleted' }), 'Você desfez: Água voltou para a comanda.'],
    [entry('bia', 'tab_closed', { description: 'Comanda', total: 8250, orders: 2 }), 'Bia fechou a comanda: 2 pedidos viraram a conta Comanda (R$ 82,50).'],
    [entry('bia', 'tab_closed', { description: 'Conta 2', total: 800, orders: 1 }), 'Bia fechou a comanda: 1 pedido virou a conta Conta 2 (R$ 8,00).'],
  ])('%#: %s', (event, text) => {
    expect(describeEvent(event, GROUP)).toBe(text)
  })

  it('um tipo que o site ainda não conhece fica de fora', () => {
    expect(describeEvent(entry('lia', 'algo_novo'), GROUP)).toBeNull()
  })
})

describe('o dia de cada linha', () => {
  const now = new Date(2026, 10, 20, 22, 0)
  it('hoje, ontem e depois a data', () => {
    expect(dayLabel(new Date(2026, 10, 20, 0, 5).toISOString(), now)).toBe('hoje')
    expect(dayLabel(new Date(2026, 10, 19, 23, 59).toISOString(), now)).toBe('ontem')
    expect(dayLabel(new Date(2026, 10, 3, 12, 0).toISOString(), now)).toBe('03/11')
  })
})

describe('quando um pagamento foi marcado', () => {
  const now = new Date(2026, 10, 20, 22, 0)
  it('hoje e ontem com a hora; antes disso, a data', () => {
    expect(momentLabel(new Date(2026, 10, 20, 21, 5).toISOString(), now)).toBe('hoje, às 21:05')
    expect(momentLabel(new Date(2026, 10, 19, 9, 30).toISOString(), now)).toBe('ontem, às 09:30')
    expect(momentLabel(new Date(2026, 10, 3, 12, 0).toISOString(), now)).toBe('em 03/11, às 12:00')
  })

  it('conta os dias de algo recente', () => {
    const now = new Date(2026, 10, 20, 22, 0)
    expect(agoLabel(new Date(2026, 10, 20, 0, 5).toISOString(), now)).toBe('hoje')
    expect(agoLabel(new Date(2026, 10, 19, 23, 59).toISOString(), now)).toBe('ontem')
    expect(agoLabel(new Date(2026, 10, 18, 23, 59).toISOString(), now)).toBe('há 2 dias')
    // Com o relógio do aparelho atrasado, a troca pareceria do futuro
    expect(agoLabel(new Date(2026, 10, 21, 8, 0).toISOString(), now)).toBe('hoje')
  })
})
