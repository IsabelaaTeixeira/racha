import { describe, expect, it } from 'vitest'
import type { Group, HistoryEntry } from '../api/groups.ts'
import { dayLabel, describeEvent } from './history.ts'

const GROUP: Group = {
  id: 'g',
  name: 'Bar do Zé',
  kind: 'quick',
  createdAt: '2026-11-20T21:00:00Z',
  you: 'lia',
  members: [
    { id: 'lia', name: 'Lia', hasAccount: true, isAdmin: true },
    { id: 'bia', name: 'Bia', hasAccount: true, isAdmin: false },
    { id: 'ana', name: 'Ana', hasAccount: false, isAdmin: false },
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
    [entry('lia', 'member_renamed', { memberId: 'ana', from: 'Anna', to: 'Ana' }), 'Você corrigiu o nome de Anna para Ana.'],
    [entry('lia', 'member_renamed', { memberId: 'lia', from: 'Lia', to: 'Lia M.' }), 'Você mudou o seu nome no racha para Lia M.'],
    [entry('bia', 'member_renamed', { memberId: 'bia', from: 'Beatriz', to: 'Bia' }), 'Beatriz mudou o nome no racha para Bia.'],
    [entry('saiu', 'member_added', { name: 'Carla' }), 'Alguém adicionou Carla.'],
    [entry('lia', 'invite_renewed'), 'Você gerou um link de convite novo. O antigo parou de funcionar.'],
    [entry('ana', 'member_claimed', { memberId: 'ana', name: 'Ana', account: 'Diego' }), 'Diego entrou pelo convite e assumiu o nome Ana.'],
    [entry('ana', 'member_claimed', { memberId: 'ana', name: 'Ana', account: 'ana' }), 'Ana entrou pelo convite e assumiu o próprio nome.'],
    [entry('lia', 'member_claimed', { memberId: 'lia', name: 'Lia', account: 'Lia' }), 'Você entrou pelo convite e assumiu o nome Lia.'],
    [entry('bia', 'member_joined', { memberId: 'bia', name: 'Bia' }), 'Bia entrou pelo convite.'],
    [entry('lia', 'admin_granted', { memberId: 'bia', name: 'Bia' }), 'Você tornou Bia admin.'],
    [entry('bia', 'admin_granted', { memberId: 'lia', name: 'Lia' }), 'Bia tornou você admin.'],
    [entry('lia', 'admin_granted', { memberId: 'bia', name: 'Bia', automatic: true }), 'Bia virou admin.'],
    [entry('bia', 'admin_left', { memberId: 'bia' }), 'Bia deixou de ser admin.'],
    [entry('lia', 'member_removed', { memberId: 'ana', name: 'Ana', account: 'Diego' }), 'Você tirou Diego do racha. O nome Ana continua, sem conta.'],
    [entry('lia', 'member_removed', { memberId: 'bia', name: 'Bia', account: 'Bia' }), 'Você tirou Bia do racha. O nome continua, sem conta.'],
    [entry('lia', 'member_deleted', { memberId: 'x', name: 'Bruno' }), 'Você tirou Bruno do racha.'],
    [entry('bia', 'member_left', { memberId: 'bia', name: 'Bia' }), 'Bia saiu do racha.'],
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
