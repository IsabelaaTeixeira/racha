import { describe, expect, it } from 'vitest'
import { installPlatform } from './install.ts'

const IPHONE =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 26_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Mobile/15E148 Safari/604.1'
const MAC = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Safari/605.1.15'
const FIREFOX_ANDROID = 'Mozilla/5.0 (Android 16; Mobile; rv:145.0) Gecko/145.0 Firefox/145.0'
const CHROME_WINDOWS =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36'

describe('qual passo a passo de instalação mostrar', () => {
  it.each([
    ['iPhone', IPHONE, 5, 'ios'],
    ['iPad, que se apresenta como Mac mas tem toque', MAC, 5, 'ios'],
    ['Mac de verdade', MAC, 0, 'desktop'],
    ['Firefox no Android', FIREFOX_ANDROID, 5, 'android'],
    ['Chrome no Windows', CHROME_WINDOWS, 0, 'desktop'],
  ] as const)('%s', (_, userAgent, touchPoints, expected) => {
    expect(installPlatform(userAgent, touchPoints)).toBe(expected)
  })
})
