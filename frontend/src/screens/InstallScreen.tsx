import type { ReactNode } from 'react'
import { Heading, HelpText, StepList } from '../components/ui/index.ts'
import { installPlatform, type InstallPlatform } from '../pwa/install.ts'
import { BackHeader, Screen } from './Screen.tsx'

// Quando o navegador não abre a instalação sozinho (iPhone, Firefox, Safari do Mac), o
// botão "Instalar o app" do perfil leva a este passo a passo. Os caminhos foram conferidos
// em 20/11/2026: no iOS 26, o Compartilhar do Safari fica dentro do botão "⋯".
type Guide = { title: string; steps: ReactNode[]; notes: ReactNode[] }

const GUIDES: Record<InstallPlatform, Guide> = {
  ios: {
    title: 'Instalar no iPhone',
    steps: [
      <>
        No Safari, toque nos três pontinhos (<strong>⋯</strong>) ao lado do endereço.
      </>,
      <>
        Toque em <strong>Compartilhar</strong>.
      </>,
      <>
        Desça a lista e toque em <strong>Adicionar à Tela de Início</strong>.
      </>,
      <>
        Deixe ligada a opção de abrir como app, se aparecer, e toque em <strong>Adicionar</strong>.
      </>,
    ],
    notes: [
      'Em iPhones com o sistema mais antigo, o Compartilhar fica direto na barra do Safari.',
      'Em outro navegador, como o Chrome, procure Adicionar à Tela de Início no botão de compartilhar.',
    ],
  },
  android: {
    title: 'Instalar no Android',
    steps: [
      <>
        Abra o menu do navegador (<strong>⋮</strong>), no canto da tela.
      </>,
      <>
        Toque em <strong>Instalar app</strong> ou <strong>Adicionar à tela inicial</strong>.
      </>,
      'Confirme.',
    ],
    notes: ['O nome da opção muda um pouco de um navegador para outro.'],
  },
  desktop: {
    title: 'Instalar no computador',
    steps: [],
    notes: [
      'No Chrome ou no Edge, clique no ícone de instalar, no fim da barra de endereço, ou procure Instalar no menu do navegador.',
      'No Safari do Mac, use o menu Arquivo e escolha Adicionar ao Dock.',
      'Se o seu navegador não tiver essa opção, use um desses.',
    ],
  },
}

export function InstallScreen() {
  const guide = GUIDES[installPlatform()]
  return (
    <Screen art="phone" header={<BackHeader title="Instalar o app" backTo="/perfil" />}>
      <Heading>{guide.title}</Heading>
      {guide.steps.length > 0 && (
        <StepList>
          {guide.steps.map((step, index) => (
            <li key={index}>{step}</li>
          ))}
        </StepList>
      )}
      {guide.notes.map((note, index) => (
        <HelpText key={index}>{note}</HelpText>
      ))}
      <HelpText>
        Depois de instalado, o Racha abre pelo ícone dele, como os outros apps, sem a barra do navegador. Se já
        instalou, é só abrir por ele.
      </HelpText>
    </Screen>
  )
}
