import { useEffect, useState, type RefObject } from 'react'

// Qual cena da página inicial está em foco: a última cujo topo já passou da linha. Antes de
// chegar às cenas, é a primeira.
export function sceneAt(tops: number[], line: number): number {
  return Math.max(0, tops.findLastIndex((top) => top < line))
}

// Acompanha a rolagem e diz qual cena mostrar no cartão. Os textos das cenas são os elementos
// com data-scene-text dentro de "story"; "stage" é a área do cartão, que fica parada na tela.
export function useScene(story: RefObject<HTMLElement | null>, stage: RefObject<HTMLElement | null>): number {
  const [scene, setScene] = useState(0)

  useEffect(() => {
    function update() {
      const texts = [...(story.current?.querySelectorAll('[data-scene-text]') ?? [])]
      const height = window.innerHeight
      // Com o cartão ao lado do texto, a cena troca no meio da tela. No celular, o cartão ocupa
      // a parte de cima, e a cena troca quando o texto aparece embaixo dele.
      const beside = (stage.current?.offsetHeight ?? 0) > height * 0.9
      setScene(sceneAt(texts.map((text) => text.getBoundingClientRect().top), height * (beside ? 0.5 : 0.82)))
    }
    update()
    window.addEventListener('scroll', update, { passive: true })
    window.addEventListener('resize', update)
    return () => {
      window.removeEventListener('scroll', update)
      window.removeEventListener('resize', update)
    }
  }, [story, stage])

  return scene
}
