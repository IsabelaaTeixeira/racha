// Salva um arquivo que veio da API no aparelho, como um download comum do navegador
export function saveFile(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  link.hidden = true
  document.body.append(link)
  link.click()
  link.remove()
  // O navegador já começou o download; o endereço temporário pode sair na próxima volta
  window.setTimeout(() => URL.revokeObjectURL(url), 0)
}
