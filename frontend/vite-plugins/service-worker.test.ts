import { describe, expect, it } from 'vitest'
import { fillWorker, precacheManifest } from './service-worker.ts'

const file = (name: string, content: string) => ({ name, content: new TextEncoder().encode(content) })

describe('a lista e a versão do service worker', () => {
  it('lista os arquivos em ordem, a partir da raiz do site', () => {
    const { urls } = precacheManifest([file('index.html', 'a'), file('assets/app.js', 'b'), file('favicon.svg', 'c')])
    expect(urls).toEqual(['/assets/app.js', '/favicon.svg', '/index.html'])
  })

  it('a versão muda quando o conteúdo de qualquer arquivo muda, mesmo com o mesmo nome', () => {
    const before = precacheManifest([file('index.html', 'a'), file('theme-init.js', 'b')]).version
    const after = precacheManifest([file('index.html', 'a'), file('theme-init.js', 'b2')]).version
    expect(after).not.toBe(before)
  })

  it('a versão não depende da ordem em que os arquivos chegam', () => {
    const one = precacheManifest([file('a.js', '1'), file('b.js', '2')]).version
    const other = precacheManifest([file('b.js', '2'), file('a.js', '1')]).version
    expect(one).toBe(other)
  })

  it('escreve a lista e a versão no lugar dos marcadores', () => {
    const filled = fillWorker('const c=`racha-${__BUILD_VERSION__}`;add(__PRECACHE_URLS__)', ['/index.html'], 'abc')
    expect(filled).toBe('const c=`racha-${"abc"}`;add(["/index.html"])')
  })

  it('para o build se o service worker sair sem os marcadores', () => {
    expect(() => fillWorker('nada aqui', [], 'abc')).toThrow(/marcadores/)
  })

  it('para o build se o service worker sair com import, que o navegador recusa', () => {
    const source = 'import{t}from"./assets/shell.js";const c=`racha-${__BUILD_VERSION__}`;add(__PRECACHE_URLS__)'
    expect(() => fillWorker(source, [], 'abc')).toThrow(/import/)
  })
})
