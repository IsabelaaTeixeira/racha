// O aviso que uma tela deixa para a próxima depois de lançar, editar ou apagar uma conta
// ("Conta salva: Pizza."), com o que o "Desfazer" precisa. Vai no estado do histórico do
// navegador, não no endereço, e aparece uma vez só.
export type ExpenseNotice = { text: string; undo?: { expenseId: string; version: number } }

export function noticeOf(state: unknown): ExpenseNotice | null {
  if (!state || typeof state !== 'object' || !('expenseNotice' in state)) return null
  const notice = state.expenseNotice
  if (!notice || typeof notice !== 'object' || !('text' in notice) || typeof notice.text !== 'string') return null
  const undo = 'undo' in notice ? notice.undo : undefined
  const valid =
    undo && typeof undo === 'object' && 'expenseId' in undo && typeof undo.expenseId === 'string' && 'version' in undo && typeof undo.version === 'number'
  return valid ? { text: notice.text, undo: { expenseId: undo.expenseId as string, version: undo.version as number } } : { text: notice.text }
}

export function noticeState(notice: ExpenseNotice): { expenseNotice: ExpenseNotice } {
  return { expenseNotice: notice }
}
