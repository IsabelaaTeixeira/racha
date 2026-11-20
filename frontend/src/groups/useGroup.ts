import { useCallback, useEffect, useState } from 'react'
import { ApiError } from '../api/client.ts'
import { groupsApi, type Group } from '../api/groups.ts'

// Carrega um racha para as telas de dentro dele (pessoa, configurações). error é a mensagem
// da API (ex.: o racha não existe, ou a pessoa não está mais nele).
export function useGroup(id: string) {
  const [group, setGroup] = useState<Group | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    let active = true
    groupsApi.get(id).then(
      (loaded) => active && setGroup(loaded),
      (failure: unknown) =>
        active && setError(failure instanceof ApiError ? failure.message : 'Algo deu errado. Tente de novo.'),
    )
    return () => {
      active = false
    }
  }, [id, attempt])

  const reload = useCallback(() => setAttempt((n) => n + 1), [])
  return { group, setGroup, error, reload }
}
