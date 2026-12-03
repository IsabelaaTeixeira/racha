import { useCallback, useEffect, useState } from 'react'
import { ApiError } from '../api/client.ts'
import { settlementApi, type Settlement } from '../api/settlement.ts'

// Carrega o acerto de um racha (quem deve a quem, os pagamentos) para as telas que precisam
// dele. reload busca de novo, depois de uma mudança.
export function useSettlement(id: string) {
  const [settlement, setSettlement] = useState<Settlement | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    let active = true
    settlementApi.get(id).then(
      (loaded) => {
        if (!active) return
        setSettlement(loaded)
        setError(null)
      },
      (failure: unknown) =>
        active && setError(failure instanceof ApiError ? failure.message : 'Algo deu errado. Tente de novo.'),
    )
    return () => {
      active = false
    }
  }, [id, attempt])

  const reload = useCallback(() => setAttempt((n) => n + 1), [])
  return { settlement, error, reload }
}
