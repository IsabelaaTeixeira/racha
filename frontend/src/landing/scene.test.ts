import { describe, expect, it } from 'vitest'
import { sceneAt } from './scene.ts'

describe('a cena da página inicial', () => {
  it('antes de chegar às cenas, fica na primeira', () => {
    expect(sceneAt([900, 1700, 2500], 400)).toBe(0)
  })

  it('é a última que já passou da linha', () => {
    expect(sceneAt([-900, -100, 700], 400)).toBe(1)
    expect(sceneAt([-900, -100, 399], 400)).toBe(2)
  })

  it('depois das cenas, fica na última', () => {
    expect(sceneAt([-2500, -1700, -900], 400)).toBe(2)
  })
})
