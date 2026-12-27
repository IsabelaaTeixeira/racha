import { createHash } from 'node:crypto'
import { readdirSync, readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import type { Plugin, ResolvedConfig } from 'vite'

// Gera o dist/sw.js a partir de src/pwa/sw.ts e escreve nele a lista dos arquivos do site
// e a versão. Só roda no build: no npm run dev não existe service worker.
const SOURCE = 'src/pwa/sw.ts'
const OUTPUT = 'sw.js'

export function listFiles(dir: string, base = dir): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const full = path.join(dir, entry.name)
    return entry.isDirectory() ? listFiles(full, base) : [path.relative(base, full).split(path.sep).join('/')]
  })
}

// A versão é um hash do nome e do conteúdo de todos os arquivos: qualquer mudança em qualquer
// arquivo gera um sw.js diferente, e é assim que o navegador percebe que há versão nova.
export function precacheManifest(files: { name: string; content: Uint8Array }[]) {
  const sorted = [...files].sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0))
  const hash = createHash('sha256')
  for (const file of sorted) hash.update(file.name).update('\0').update(file.content).update('\0')
  return { urls: sorted.map((file) => `/${file.name}`), version: hash.digest('hex').slice(0, 16) }
}

export function fillWorker(source: string, urls: string[], version: string): string {
  if (!source.includes('__PRECACHE_URLS__') || !source.includes('__BUILD_VERSION__')) {
    throw new Error(`${OUTPUT} saiu do build sem os marcadores da lista de arquivos e da versão`)
  }
  // Um arquivo usado pelo service worker e pelo site vira um pedaço à parte, com import, e o
  // navegador recusa import num service worker comum: ele não seria instalado, sem nenhum aviso
  if (/^\s*import\b/m.test(source)) throw new Error(`${OUTPUT} saiu do build com import: ele não pode dividir arquivos com o site`)
  return source.replaceAll('__PRECACHE_URLS__', JSON.stringify(urls)).replaceAll('__BUILD_VERSION__', JSON.stringify(version))
}

export function serviceWorker(): Plugin {
  let config: ResolvedConfig
  return {
    name: 'racha:service-worker',
    apply: 'build',
    configResolved(resolved) {
      config = resolved
    },
    buildStart() {
      this.emitFile({ type: 'chunk', id: path.resolve(config.root, SOURCE), fileName: OUTPUT })
    },
    // No fim do build, com tudo já em dist (inclusive o index.html e a pasta public)
    closeBundle() {
      const outDir = path.resolve(config.root, config.build.outDir)
      const workerPath = path.join(outDir, OUTPUT)
      // As fontes .woff são a reserva para navegadores antigos, que usam a rede: todo navegador
      // com service worker lê .woff2, e guardar as duas dobraria o download das fontes
      const files = listFiles(outDir)
        .filter((name) => name !== OUTPUT && !name.endsWith('.map') && !name.endsWith('.woff'))
        .map((name) => ({ name, content: readFileSync(path.join(outDir, name)) }))
      const { urls, version } = precacheManifest(files)
      writeFileSync(workerPath, fillWorker(readFileSync(workerPath, 'utf8'), urls, version))
    },
  }
}
