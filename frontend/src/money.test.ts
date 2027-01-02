import { describe, expect, it } from 'vitest'
import { dateLabel, distribute, formatMoney, formatPercent, localToday, moneyInput, parseMoney, parsePercent, serviceFee, sharedItemText } from './money.ts'

describe('dinheiro', () => {
  it('mostra os valores como a API escreve nas mensagens', () => {
    expect(formatMoney(0)).toBe('R$ 0,00')
    expect(formatMoney(5)).toBe('R$ 0,05')
    expect(formatMoney(123456)).toBe('R$ 1.234,56')
    expect(formatMoney(100_000_000)).toBe('R$ 1.000.000,00')
    expect(formatMoney(-1760)).toBe('-R$ 17,60')
    expect(moneyInput(19600)).toBe('196,00')
  })

  it('entende o valor digitado do jeito brasileiro e o ponto de alguns teclados', () => {
    expect(parseMoney('196')).toBe(19600)
    expect(parseMoney('196,5')).toBe(19650)
    expect(parseMoney(' 196,50 ')).toBe(19650)
    expect(parseMoney('1.234,56')).toBe(123456)
    expect(parseMoney('R$ 12')).toBe(1200)
    expect(parseMoney('196.50')).toBe(19650)
    expect(parseMoney('1.234')).toBe(123400)
    for (const wrong of ['', 'abc', '12,345', '1,2,3', '-5', '12.34.56', '1.23,4']) expect(parseMoney(wrong)).toBeNull()
  })

  it('porcentagens em centésimos de ponto, como na API', () => {
    expect(parsePercent('10')).toBe(1000)
    expect(parsePercent('12,5')).toBe(1250)
    expect(parsePercent('33.33')).toBe(3333)
    expect(parsePercent('10%')).toBe(1000)
    expect(parsePercent('dez')).toBeNull()
    expect(formatPercent(1050)).toBe('10,5%')
    expect(formatPercent(3333)).toBe('33,33%')
    expect(formatPercent(10_000)).toBe('100%')
  })

  it('a taxa arredonda para o centavo mais próximo, como na API', () => {
    expect(serviceFee(1235, 1000)).toBe(124)
    expect(serviceFee(1234, 1000)).toBe(123)
    expect(serviceFee(15400, 1000)).toBe(1540)
  })

  it('divide como o motor: centavos que sobram, na ordem, só para quem tinha fração', () => {
    expect(distribute(10000, [1, 1, 1])).toEqual([3334, 3333, 3333])
    expect(distribute(2, [2, 1, 1])).toEqual([1, 1, 0])
    expect(distribute(9000, [0, 1, 1])).toEqual([0, 4500, 4500])
    expect(distribute(100, [0, 0])).toEqual([0, 0])
    // Num pedido, quem fica com o centavo só se sabe no total da conta
    expect(sharedItemText(4500, 3)).toBe('R$ 15,00 pra cada um dos 3.')
    expect(sharedItemText(4000, 3)).toBe('R$ 13,33 pra cada um dos 3; o centavo que sobra entra no total da conta.')
    expect(sharedItemText(5000, 3)).toBe('R$ 16,66 pra cada um dos 3; os 2 centavos que sobram entram no total da conta.')
  })

  it('o dia de hoje e as datas da API, no fuso do aparelho', () => {
    const now = new Date(2026, 10, 20, 23, 30)
    expect(localToday(now)).toBe('2026-11-20')
    expect(dateLabel('2026-11-20', now)).toBe('hoje')
    expect(dateLabel('2026-11-19', now)).toBe('ontem')
    expect(dateLabel('2026-03-02', now)).toBe('02/03')
  })
})
