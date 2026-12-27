import { useId, useState, type ReactNode } from 'react'
import {
  Badge,
  Block,
  Button,
  Card,
  CheckCard,
  ChevronLeftIcon,
  ChevronRightIcon,
  Chip,
  CloseIcon,
  CodeBlock,
  ConfirmBox,
  EmptyState,
  ErrorText,
  Explain,
  GhostIconButton,
  HelpText,
  Hero,
  IconButton,
  Label,
  LinkButton,
  ListCard,
  PencilIcon,
  MoneyField,
  OptionCard,
  Pill,
  Row,
  SettingsIcon,
  SmallButton,
  StepList,
  StepProgress,
  Switch,
  TabPanel,
  Tabs,
  Tag,
  TextField,
  Toast,
} from '../components/ui/index.ts'
import type { ThemePreference } from '../theme/theme.ts'
import { useTheme } from '../theme/useTheme.ts'
import { EmptyBeerArt } from '../screens/Art.tsx'

// Vitrine dos componentes, só no desenvolvimento (npm run dev, em /vitrine).
// Mostra cada componente no claro e no escuro, lado a lado, na largura de um celular.
export function Showcase() {
  const { preference, setPreference } = useTheme()
  const appearance: Array<[ThemePreference, string]> = [
    ['light', 'Claro'],
    ['dark', 'Escuro'],
    ['system', 'Seguir o celular'],
  ]

  return (
    <main className="min-h-screen bg-background px-5 py-6 text-ink">
      <div className="mx-auto flex max-w-[860px] flex-col gap-4">
        <h1 className="m-0 font-display text-[28px] font-extrabold">Vitrine do Racha</h1>
        <HelpText>
          Cada componente nos dois temas. As colunas têm a largura de um celular (390 px). A aparência abaixo muda só o
          fundo desta página, como a escolha do perfil muda o app.
        </HelpText>
        <div role="group" aria-label="Aparência" className="flex flex-wrap gap-2.5">
          {appearance.map(([value, label]) => (
            <Pill key={value} pressed={preference === value} onClick={() => setPreference(value)}>
              {label}
            </Pill>
          ))}
        </div>
      </div>
      <div className="mx-auto mt-6 flex max-w-[860px] flex-wrap justify-center gap-5">
        <ThemeColumn theme="light" title="Claro" />
        <ThemeColumn theme="dark" title="Escuro" />
      </div>
    </main>
  )
}

function ThemeColumn({ theme, title }: { theme: 'light' | 'dark'; title: string }) {
  const id = useId()
  const [tab, setTab] = useState<'resumo' | 'contas' | 'pessoas' | 'historico'>('resumo')
  const [who, setWho] = useState<string[]>(['Você', 'Carla'])
  const [simplify, setSimplify] = useState(true)
  const [method, setMethod] = useState('igual')
  const [authorized, setAuthorized] = useState(false)
  const [toastVisible, setToastVisible] = useState(true)

  const toggleWho = (name: string) =>
    setWho((current) => (current.includes(name) ? current.filter((n) => n !== name) : [...current, name]))

  return (
    <section
      data-theme={theme}
      aria-label={`Tema ${title.toLowerCase()}`}
      className="flex w-[390px] max-w-full flex-col gap-6 rounded-sm border-2 border-border bg-background px-5 py-5 text-ink"
    >
      <h2 className="m-0 font-display text-lg font-extrabold">{title}</h2>

      <Group title="Tipografia">
        <p className="m-0 font-display text-[28px] leading-[1.2] font-extrabold">Bar do Zé</p>
        <p className="m-0 font-display text-lg font-extrabold">Quem tá devendo</p>
        <HelpText>Anote cada pedido quando chegar.</HelpText>
        <ErrorText>Passou R$ 12,00 do total.</ErrorText>
        <p className="m-0 text-[15px] tabular-nums">R$ 1.234,56 · R$ 76,26 · R$ 154,72</p>
      </Group>

      <Group title="Botões">
        <Button>Continuar</Button>
        <Button variant="blue">Pagar minha parte</Button>
        <Button variant="light">Lançar outra conta</Button>
        <Button variant="danger">Apagar o racha</Button>
        <Button disabled>Continuar (desligado)</Button>
        <div className="flex flex-wrap items-center gap-2.5">
          <SmallButton>Tornar admin</SmallButton>
          <SmallButton variant="pay">Pagar</SmallButton>
        </div>
        <div className="flex flex-wrap items-center gap-6">
          <LinkButton>Fechar a conta</LinkButton>
          <LinkButton size="sm">Por que esse valor?</LinkButton>
        </div>
        <div className="flex items-center gap-3">
          <IconButton label="Voltar">
            <ChevronLeftIcon />
          </IconButton>
          <IconButton label="Configurações do racha">
            <SettingsIcon />
          </IconButton>
          <IconButton label="Fechar">
            <CloseIcon />
          </IconButton>
          <GhostIconButton label="Tirar Diego">
            <CloseIcon size={18} />
          </GhostIconButton>
          <GhostIconButton label="Corrigir o nome de Diego">
            <PencilIcon size={18} />
          </GhostIconButton>
        </div>
      </Group>

      <Group title="Abas">
        <Tabs
          idPrefix={`${id}-abas`}
          label="Partes do racha"
          value={tab}
          onChange={setTab}
          items={[
            { id: 'resumo', label: 'Resumo' },
            { id: 'contas', label: 'Contas' },
            { id: 'pessoas', label: 'Pessoas' },
            { id: 'historico', label: 'Histórico' },
          ]}
        />
        <TabPanel idPrefix={`${id}-abas`} tab={tab}>
          <HelpText>Conteúdo da aba “{tab}”.</HelpText>
        </TabPanel>
      </Group>

      <Group title="Escolhas">
        <div role="group" aria-label="Quem pediu" className="flex flex-wrap gap-2.5">
          {['Você', 'Aline', 'Carla', 'Diego'].map((name) => (
            <Pill key={name} pressed={who.includes(name)} onClick={() => toggleWho(name)}>
              {name}
            </Pill>
          ))}
        </div>
        <div className="flex items-center gap-3">
          <span id={`${id}-simplificar`} className="flex-1 text-base font-bold">
            Simplificar dívidas
          </span>
          <Switch checked={simplify} onChange={setSimplify} labelledBy={`${id}-simplificar`} />
        </div>
        <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
          <legend className="pb-2 font-display text-lg font-extrabold">Como dividir?</legend>
          {[
            ['igual', 'Por igual', 'Todo mundo paga o mesmo.'],
            ['itens', 'Por itens', 'Cada um paga o que consumiu.'],
            ['misto', 'Misto', 'Uns itens à parte, o resto por igual.'],
          ].map(([value, title, description]) => (
            <OptionCard
              key={value}
              name={`${id}-metodo`}
              value={value}
              checked={method === value}
              onChange={setMethod}
              description={description}
            >
              {title}
            </OptionCard>
          ))}
        </fieldset>
        <CheckCard checked={authorized} onChange={setAuthorized}>
          A Carla me passou esta chave e autorizou
        </CheckCard>
      </Group>

      <Group title="Campos">
        <Label variant="question" htmlFor={`${id}-nome`}>
          Onde é o rolê?
        </Label>
        <TextField id={`${id}-nome`} size="lg" defaultValue="Bar do Zé" />
        <Label htmlFor={`${id}-pix`}>Chave Pix</Label>
        <TextField id={`${id}-pix`} placeholder="CPF, celular, e-mail ou chave aleatória" />
        <Label htmlFor={`${id}-valor-grande`}>Valor da conta</Label>
        <MoneyField id={`${id}-valor-grande`} size="lg" defaultValue="215,60" />
        <Label htmlFor={`${id}-valor`}>Valor do pedido</Label>
        <MoneyField id={`${id}-valor`} defaultValue="96,00" />
        <MoneyField aria-label="Valor pago pela Aline" size="sm" defaultValue="16,00" />
      </Group>

      <Group title="Selos">
        <div className="flex flex-wrap items-center gap-2">
          <Chip variant="owing">devendo</Chip>
          <Chip variant="paid">pago</Chip>
          <Chip variant="neutral">nada a acertar</Chip>
        </div>
        <Chip variant="owing" size="lg">
          deve R$ 76,26
        </Chip>
        <div className="flex flex-wrap items-center gap-2">
          <Badge variant="blue">admin</Badge>
          <Badge>tem conta</Badge>
          <Badge>sem conta</Badge>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Tag kind="quick" />
          <Tag kind="ongoing" />
        </div>
      </Group>

      <Group title="Superfícies">
        <StepProgress current={2} total={4} />
        <Hero>
          <p className="m-0 font-display text-[21px] font-semibold">Você recebe</p>
          <p className="m-0 font-display text-[36px] font-extrabold tabular-nums">R$ 154,72</p>
          <p className="m-0 text-[15px]">de 3 pessoas</p>
        </Hero>
        <Card className="px-3.5 pt-0.5 pb-0.5">
          <p className="m-0 py-2.5 font-display text-lg font-extrabold">Quem tá devendo</p>
          <Row>
            <span className="flex-grow text-base font-bold">
              Carla <span className="tabular-nums">R$ 76,26</span>
            </span>
            <SmallButton variant="pay">Pagar</SmallButton>
          </Row>
          <Row>
            <span className="flex-grow text-base font-bold">
              Aline <span className="tabular-nums">R$ 17,60</span>
            </span>
            <Chip variant="paid">pago</Chip>
          </Row>
        </Card>
        <ListCard>
          <span className="flex w-full items-center gap-2.5">
            <span className="flex flex-grow flex-col gap-[3px]">
              <span className="text-base font-bold">Comanda</span>
              <span className="text-[13px] text-ink-2">pago por você · lançada por você</span>
            </span>
            <span className="text-[15px] font-bold whitespace-nowrap tabular-nums">R$ 215,60</span>
            <ChevronRightIcon size={18} />
          </span>
        </ListCard>
        <Block selected>
          <p className="m-0 text-base font-bold">Balde de cerveja · R$ 96,00</p>
          <p className="m-0 text-[13px] text-ink-2">R$ 32,00 para cada um dos 3</p>
        </Block>
        <Block>
          <p className="m-0 text-base font-bold">Porção de batata · R$ 40,00</p>
          <p className="m-0 text-[13px] text-ink-2">Toque em quem consumiu.</p>
        </Block>
        <Explain>
          A Carla pediu o balde, a porção e a caipirinha. A parte dela é R$ 69,33, mais 10% de serviço: R$ 76,26.
        </Explain>
        <ConfirmBox>
          <p className="m-0 text-[15px] font-bold">Apagar o racha? Isso não tem volta.</p>
          <div className="flex gap-2.5">
            <SmallButton>Cancelar</SmallButton>
          </div>
        </ConfirmBox>
        <EmptyState title="Nenhuma conta ainda." art={<EmptyBeerArt />}>
          <HelpText>Lança aqui cada gasto do grupo.</HelpText>
        </EmptyState>
        <CodeBlock>00020126580014BR.GOV.BCB.PIX0136exemplo-de-chave-aleatoria520400005303986</CodeBlock>
        <StepList>
          <li>Abra o app do seu banco e escolha Pix.</li>
          <li>Escolha “Pix copia e cola” e cole o código.</li>
          <li>Confira o valor e o nome, e confirme.</li>
        </StepList>
        {toastVisible ? (
          <Toast actionLabel="Desfazer" onAction={() => setToastVisible(false)}>
            Caipirinha anotada.
          </Toast>
        ) : (
          <LinkButton size="sm" onClick={() => setToastVisible(true)}>
            Mostrar o aviso de novo
          </LinkButton>
        )}
      </Group>
    </section>
  )
}

function Group({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-3">
      <h3 className="m-0 text-xs font-bold tracking-[1.2px] text-ink-2 uppercase">{title}</h3>
      {children}
    </div>
  )
}
