import { useEffect, useId, type ReactNode } from 'react'
import { ClockIcon } from '../components/ui/index.ts'
import { cx } from '../components/ui/cx.ts'
import { useSession } from '../session/context.ts'
import { CONTROLLER, PRIVACY_UPDATED_AT, TERMS_UPDATED_AT } from '../site.ts'
import { ContactLink, SiteFooter, TextLink } from './SiteParts.tsx'

// A privacidade e os termos de uso (decisões de 23/12/2026): o resumo no topo, o índice e o
// texto completo em perguntas. Abrem para todos, tenham entrado ou não, e até sem a API.
// No celular, o índice vem depois do resumo; no computador, ele fica numa coluna à esquerda.

type Section = { id: string; title: string; body: ReactNode }
type Page = 'privacidade' | 'termos'

const DATE = new Intl.DateTimeFormat('pt-BR', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' })

function P({ children }: { children: ReactNode }) {
  return <p className="m-0 text-base leading-[1.55] lg:leading-[1.6]">{children}</p>
}

function List({ children }: { children: ReactNode }) {
  return <ul className="m-0 flex list-disc flex-col gap-1.5 pl-5 text-base leading-[1.55] lg:leading-[1.6]">{children}</ul>
}

// Quem mantém o Racha: um link para a página pessoal, quando ela existir (src/site.ts)
function ControllerName() {
  return CONTROLLER.url ? (
    <a href={CONTROLLER.url} className="underline">
      {CONTROLLER.name}
    </a>
  ) : (
    <>{CONTROLLER.name}</>
  )
}

// O título da aba do navegador, enquanto a página está aberta
function usePageTitle(title: string) {
  useEffect(() => {
    const previous = document.title
    document.title = `${title} · Racha`
    return () => {
      document.title = previous
    }
  }, [title])
}

// Quem abre um link com #, como /privacidade#cookies, chega na seção: o navegador procura a
// seção antes de o app desenhar a página, então a página procura de novo quando aparece
function useScrollToHash() {
  useEffect(() => {
    const id = decodeURIComponent(window.location.hash.slice(1))
    if (id) document.getElementById(id)?.scrollIntoView?.()
  }, [])
}

function PageLink({ page, current, children }: { page: Page; current: Page; children: ReactNode }) {
  const here = page === current
  return (
    <TextLink
      to={`/${page}`}
      plain={here}
      aria-current={here ? 'page' : undefined}
      className={cx('hidden py-2.5 lg:inline-block', here && 'border-b-[3px] border-mustard text-ink hover:text-ink')}
    >
      {children}
    </TextLink>
  )
}

function LegalPage({
  page,
  title,
  updated,
  summary,
  sections,
}: {
  page: Page
  title: string
  updated: { label: string; date: string }
  summary: Array<[string, string]>
  sections: Section[]
}) {
  const { session } = useSession()
  const id = useId()
  usePageTitle(title)
  useScrollToHash()

  return (
    <div className="flex min-h-dvh flex-col bg-background text-ink">
      <header className="border-b-2 border-dashed border-line">
        <div className="mx-auto flex w-full max-w-[1152px] items-center justify-between gap-4 px-6 py-3 lg:px-16 lg:py-4">
          <TextLink to="/" plain className="py-2 font-display text-2xl font-extrabold text-ink hover:text-ink lg:text-[26px]">
            Racha
          </TextLink>
          <nav aria-label="Páginas" className="flex items-center gap-7 text-[15px] font-bold">
            <PageLink page="privacidade" current={page}>
              Privacidade
            </PageLink>
            <PageLink page="termos" current={page}>
              Termos de uso
            </PageLink>
            {/* Enquanto a sessão carrega, nenhum dos dois: evita trocar o texto na frente da pessoa */}
            {session.status === 'authenticated' && (
              <TextLink to="/" className="py-2.5">
                Seus rachas
              </TextLink>
            )}
            {(session.status === 'anonymous' || session.status === 'unavailable') && (
              <TextLink to="/entrar" className="py-2.5">
                Entrar
              </TextLink>
            )}
          </nav>
        </div>
      </header>

      <div className="mx-auto w-full max-w-[1152px] flex-1 px-6 pt-6 pb-10 lg:px-16 lg:pt-12 lg:pb-16">
        <main className="relative flex max-w-[720px] flex-col gap-5 lg:ml-[304px] lg:gap-8">
          <div className="flex flex-col gap-1.5 lg:gap-2">
            <h1 className="m-0 font-display text-4xl leading-[1.1] font-extrabold lg:text-5xl">{title}</h1>
            <p className="m-0 text-[13px] leading-[1.45] text-ink-3 lg:text-sm">
              {updated.label} <time dateTime={updated.date}>{DATE.format(new Date(updated.date))}</time>
            </p>
          </div>

          {/* O herói do app (Hero), com mais respiro: as mesmas cores nos dois temas */}
          <div
            data-surface="blue"
            className="flex flex-col gap-3.5 rounded-sm border-2 border-border bg-blue p-[18px] text-on-blue shadow-hero lg:gap-4 lg:px-7 lg:py-6"
          >
            <h2 className="m-0 font-display text-xl leading-[1.25] font-extrabold lg:text-[22px]">Em resumo</h2>
            <dl className="m-0 flex flex-col gap-3 lg:grid lg:grid-cols-[180px_minmax(0,1fr)] lg:gap-x-5 lg:gap-y-3.5">
              {summary.map(([term, text]) => (
                <div key={term} className="lg:contents">
                  <dt className="text-xs font-bold tracking-[0.08em] text-ink-2 uppercase lg:pt-0.5">{term}</dt>
                  <dd className="m-0 mt-0.5 text-[15px] leading-[1.45] lg:mt-0">{text}</dd>
                </div>
              ))}
            </dl>
          </div>

          {/* No computador, o índice sai do fluxo e acompanha a leitura na coluna da esquerda */}
          <div className="lg:absolute lg:inset-y-0 lg:-left-[304px] lg:w-60">
            <nav aria-labelledby={`${id}-indice`} className="flex flex-col gap-1.5 lg:sticky lg:top-8 lg:gap-2 lg:pt-2">
              <h2 id={`${id}-indice`} className="m-0 text-xs font-bold tracking-[0.08em] text-ink-3 uppercase">
                Nesta página
              </h2>
              <ol className="m-0 pl-[22px] text-[15px] leading-[1.4] font-semibold">
                {sections.map((section) => (
                  <li key={section.id}>
                    <a href={`#${section.id}`} className="inline-block py-1 underline">
                      {section.title}
                    </a>
                  </li>
                ))}
              </ol>
            </nav>
          </div>

          {sections.map((section) => (
            <section
              key={section.id}
              id={section.id}
              className="flex scroll-mt-4 flex-col gap-2.5 border-t-2 border-dashed border-line pt-5 lg:pt-[22px]"
            >
              <h2 className="m-0 font-display text-[22px] leading-[1.25] font-extrabold lg:text-[26px]">{section.title}</h2>
              {section.body}
            </section>
          ))}
        </main>
      </div>

      <div className="mx-auto w-full max-w-[1152px] px-6 lg:px-16">
        <SiteFooter className="mb-3 lg:mb-4" />
      </div>
    </div>
  )
}

// Cada dado, para que serve e por quanto tempo fica. Os prazos dos registros de acesso estão
// também no Caddyfile e no deploy/README.md: mudam juntos.
const DATA: Array<{ data: string; purpose: string; keep: string }> = [
  { data: 'E-mail', purpose: 'Para entrar e receber os avisos da conta', keep: 'Enquanto você tiver conta' },
  {
    data: 'Seu nome nos rachas',
    purpose: 'Para mostrar quem deve a quem',
    keep: 'Enquanto o racha existir, mesmo depois de excluir a conta',
  },
  { data: 'Contas e pagamentos', purpose: 'Para calcular os saldos', keep: 'Enquanto o racha existir' },
  {
    data: 'Chave Pix',
    purpose: 'Para gerar o QR code de quem vai te pagar',
    keep: 'Até você apagar. Fica guardada criptografada',
  },
  {
    data: 'Pedidos de login',
    purpose: 'Para mandar o link e o código e barrar tentativas repetidas',
    keep: 'Até 1 dia',
  },
  {
    data: 'Registros de acesso',
    purpose: 'Para proteger o app de ataques e contar as visitas',
    keep: '7 dias com o IP inteiro, depois até 30 dias sem o final',
  },
  { data: 'Cookie de sessão', purpose: 'Para manter você conectado', keep: 'Até 30 dias, ou até você sair' },
  {
    data: 'Cópias de segurança',
    purpose: 'Para recuperar o app depois de uma falha',
    keep: 'Até 30 dias, criptografadas',
  },
]

// A tabela vira uma lista no celular, onde três colunas não cabem
function DataTable() {
  const box = 'rounded-sm border-2 border-border bg-surface shadow-button'
  const cell = 'px-4 py-3 align-top'
  return (
    <>
      <ul className={cx('m-0 mt-0.5 list-none p-0 lg:hidden', box)}>
        {DATA.map((row, index) => (
          <li key={row.data} className={cx('px-3.5 py-3', index > 0 && 'border-t-2 border-dashed border-line')}>
            <p className="m-0 text-[15px] font-bold">{row.data}</p>
            <p className="m-0 mt-0.5 text-sm leading-[1.4] text-ink-2">{row.purpose}</p>
            <p className="m-0 mt-1.5 flex items-start gap-1.5 text-[13px] leading-[1.45] font-semibold text-ink-3">
              <ClockIcon size={14} className="mt-0.5 shrink-0" />
              <span>{row.keep}</span>
            </p>
          </li>
        ))}
      </ul>
      <div className={cx('hidden overflow-hidden lg:mt-1.5 lg:block', box)}>
        <table className="w-full border-collapse text-[15px] leading-[1.45]">
          <thead>
            <tr className="bg-neutral-bg">
              <th scope="col" className="w-[190px] border-b-2 border-border px-4 py-3 text-left text-[13px] font-bold text-neutral-text">
                Dado
              </th>
              <th scope="col" className="border-b-2 border-border px-4 py-3 text-left text-[13px] font-bold text-neutral-text">
                Para quê
              </th>
              <th scope="col" className="w-[250px] border-b-2 border-border px-4 py-3 text-left text-[13px] font-bold text-neutral-text">
                Por quanto tempo
              </th>
            </tr>
          </thead>
          <tbody>
            {DATA.map((row, index) => {
              const line = index > 0 && 'border-t-2 border-dashed border-line'
              return (
                <tr key={row.data}>
                  <th scope="row" className={cx(cell, line, 'text-left font-bold')}>
                    {row.data}
                  </th>
                  <td className={cx(cell, line, 'text-ink-2')}>{row.purpose}</td>
                  <td className={cx(cell, line, 'font-semibold text-ink-3')}>{row.keep}</td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
    </>
  )
}

const PRIVACY_SUMMARY: Array<[string, string]> = [
  [
    'O que guardamos',
    'Seu e-mail, o nome que você escolhe, os rachas e as contas que você lança e a chave Pix, se cadastrar uma.',
  ],
  ['Para quê', 'Só para o app funcionar. Sem anúncios, e nenhum dado é vendido.'],
  [
    'Com quem',
    'Com as pessoas dos seus rachas, com quem tiver o link de consulta deles e com os serviços que mantêm o app no ar. O servidor fica no Chile.',
  ],
  [
    'Por quanto tempo',
    'Enquanto você tiver conta. Ao excluir, a conta sai na hora; o seu nome fica nos rachas para as contas fecharem, e as cópias de segurança somem em até 30 dias.',
  ],
  ['Seus direitos', 'Baixe os seus dados ou exclua a conta no perfil, quando quiser. Dúvidas: contato@racha.dev.'],
]

const PRIVACY_SECTIONS: Section[] = [
  {
    id: 'quem-cuida',
    title: 'Quem cuida dos seus dados?',
    body: (
      <>
        <P>
          O Racha é mantido por <ControllerName />, pessoa física, que decide como os dados são usados (o controlador, na
          linguagem da LGPD). Para qualquer pedido sobre os seus dados, escreva para <ContactLink />.
        </P>
        <P>
          Como o Racha é um agente de tratamento de pequeno porte, ele não precisa nomear um encarregado de dados
          (Resolução CD/ANPD nº 2/2022). Esse e-mail é o canal para falar sobre os seus dados.
        </P>
      </>
    ),
  },
  {
    id: 'dados',
    title: 'Que dados o Racha guarda?',
    body: (
      <>
        <P>Só o que o app usa. Cada dado, para que serve e por quanto tempo fica guardado:</P>
        <DataTable />
        <P>
          Se você entra com o Google, ele manda ao Racha o seu e-mail, o seu nome e um identificador da sua conta Google. O
          nome vira o seu nome nos rachas, e você pode mudar no perfil. A foto e o resto da conta Google não são guardados.
        </P>
        <P>
          Os registros de acesso guardam o endereço da página aberta, a hora, o IP, o navegador e se deu certo. Os códigos
          dos convites e dos links de consulta são apagados do endereço antes de gravar.
        </P>
        <P>
          Nos rachas também ficam os nomes de quem não tem conta, digitados por quem está no racha. Um admin pode informar
          a chave Pix de uma pessoa sem conta, com a autorização dela: a chave fica criptografada e, no Racha rápido, sai
          sozinha quando o racha encerra e o link de consulta vence.
        </P>
        <P>
          O Racha não pede CPF, telefone, localização nem acesso aos seus contatos. Só se você usar o CPF ou o telefone
          como chave Pix é que ele fica guardado, como chave.
        </P>
      </>
    ),
  },
  {
    id: 'para-que',
    title: 'Para que eles são usados?',
    body: (
      <>
        <P>
          Para o app funcionar: entrar, guardar os rachas, calcular quem deve a quem e montar o Pix. Na LGPD, isso é a
          execução do contrato (art. 7º, V): sem esses dados, o app não funciona.
        </P>
        <P>
          Para proteger o app de ataques e saber quantas pessoas o visitam, com os registros de acesso. Aqui a base é o
          legítimo interesse (art. 7º, IX): o IP inteiro fica só 7 dias, e das visitas só sobra o total de cada dia.
        </P>
        <P>
          Os e-mails do Racha são só os da conta: o link e o código para entrar e os avisos de segurança, como a troca da
          chave Pix e a conta excluída. O Racha não manda propaganda, não usa os dados para anúncios e não monta perfil
          de ninguém.
        </P>
      </>
    ),
  },
  {
    id: 'com-quem',
    title: 'Com quem eles são compartilhados?',
    body: (
      <>
        <P>
          Com as pessoas dos rachas em que você está: elas veem o seu nome, as contas que você lançou e a sua chave Pix na
          hora de te pagar.
        </P>
        <P>
          Com quem tem o link de consulta de um racha: sem precisar de conta, o link mostra os nomes, quem deve quanto a
          quem, os pagamentos e a comanda aberta. Para a pessoa conseguir pagar, ele também mostra o código do Pix, que
          contém a chave Pix de quem tem a receber, e avisa se ela mudou nos últimos 7 dias. Só passe o link para quem
          está no racha. Um admin pode desligar o link quando quiser.
        </P>
        <P>
          E com os serviços que mantêm o app no ar: o servidor, o envio de e-mails, as cópias de segurança e o domínio.
          O servidor, que guarda os dados do app, fica no Chile, e alguns dos outros serviços também ficam fora do Brasil.
          Eles só usam os dados para prestar esse serviço. Se você entra com o Google, o Google fica sabendo que você
          entrou no Racha.
        </P>
        <P>Nenhum dado é vendido. Os dados só são entregues a outra pessoa ou órgão se a lei ou um juiz obrigar.</P>
      </>
    ),
  },
  {
    id: 'quanto-tempo',
    title: 'Por quanto tempo eles ficam guardados?',
    body: (
      <>
        <P>Os prazos de cada dado estão na tabela acima. Quando você exclui a conta:</P>
        <List>
          <li>o e-mail, a chave Pix e as sessões saem na hora;</li>
          <li>
            o seu nome fica nos rachas como uma pessoa sem conta, com as contas e os saldos, para quem ficou continuar
            sabendo quem deve a quem;
          </li>
          <li>
            os rachas em que só você tinha conta são apagados junto, a não ser que tenham dívida em aberto ou uma comanda
            aberta: aí eles ficam, para quem não tem conta acompanhar pelo link.
          </li>
        </List>
        <P>
          Os dados saem do app na hora, mas ainda existem, por até 30 dias, nas cópias de segurança criptografadas, que
          servem só para recuperar o app depois de uma falha. Se uma cópia for usada nesse prazo, a sua exclusão é refeita
          antes de o app voltar. Para isso, o Racha guarda por 30 dias só o identificador aleatório da conta excluída,
          sem e-mail e sem nome.
        </P>
      </>
    ),
  },
  {
    id: 'seus-direitos',
    title: 'Como baixar ou excluir os seus dados?',
    body: (
      <>
        <P>No perfil, a qualquer hora, você pode:</P>
        <List>
          <li>baixar os seus dados, num arquivo que outros programas conseguem ler (JSON);</li>
          <li>mudar o seu nome e a sua chave Pix;</li>
          <li>excluir a conta.</li>
        </List>
        <P>
          Para os outros direitos da LGPD (art. 18), como confirmar se o Racha tem dados seus, corrigir um dado que você
          não consegue mudar no app, saber com quem eles são compartilhados ou se opor a um uso, escreva para{' '}
          <ContactLink />. A resposta chega em até 15 dias.
        </P>
        <P>
          Se o seu nome está num racha e você não tem conta, peça a um admin do racha para mudar ou tirar o seu nome, ou
          escreva para o mesmo e-mail.
        </P>
        <P>
          Se a resposta não resolver, você pode reclamar à Autoridade Nacional de Proteção de Dados (ANPD), em{' '}
          <a href="https://www.gov.br/anpd" className="underline">
            gov.br/anpd
          </a>
          .
        </P>
      </>
    ),
  },
  {
    id: 'criancas',
    title: 'Crianças e adolescentes',
    body: (
      <>
        <P>
          Só quem tem 18 anos ou mais pode criar uma conta: quem entra confirma isso na primeira vez. Quem tem menos pode
          participar de um racha como pessoa sem conta, pelo nome que alguém do racha digitar, e acompanhar pelo link de
          consulta.
        </P>
        <P>
          Se você é responsável por uma criança ou um adolescente e quer tirar o nome dela de um racha, ou acha que ela
          criou uma conta, escreva para <ContactLink />, e os dados são apagados.
        </P>
      </>
    ),
  },
  {
    id: 'cookies',
    title: 'Cookies e o que fica no seu aparelho',
    body: (
      <>
        <P>
          O Racha usa um cookie só: o da sessão, que mantém você conectado. Ele é necessário para o app funcionar, por isso
          não há aviso de cookies. Não há cookies de anúncios nem de estatísticas, e nenhum script de outras empresas.
        </P>
        <P>
          O app também guarda no seu aparelho, sem mandar para o servidor: o tema que você escolheu, quem você é em cada
          link de consulta que abriu e, por até uma hora, o que você estava fazendo quando precisou entrar de novo (como o
          e-mail do login, o convite aberto ou a chave Pix que estava digitando).
        </P>
        <P>
          As visitas são contadas no servidor, a partir dos registros de acesso. Fica guardado só o total de visitas de
          cada página por dia, sem IP.
        </P>
      </>
    ),
  },
  {
    id: 'seguranca',
    title: 'Como os dados são protegidos?',
    body: (
      <List>
        <li>Tudo trafega com HTTPS.</li>
        <li>Não existe senha para vazar: você entra pelo link ou pelo código do e-mail, ou pelo Google.</li>
        <li>
          O banco guarda só um resumo (hash) das sessões e dos links e códigos de login: um vazamento do banco não dá acesso
          a nenhuma conta.
        </li>
        <li>As chaves Pix ficam criptografadas, e as cópias de segurança também.</li>
        <li>Trocar a chave Pix e excluir a conta pedem um login recente e mandam um aviso por e-mail.</li>
      </List>
    ),
  },
  {
    id: 'incidentes',
    title: 'Se algo der errado com os dados',
    body: (
      <P>
        Se um incidente de segurança, como um vazamento, puder causar risco ou dano relevante a você, você recebe um aviso
        por e-mail, e a ANPD também é avisada, como a LGPD manda (art. 48). O aviso diz o que aconteceu, quais dados foram
        afetados e o que fazer.
      </P>
    ),
  },
  {
    id: 'mudancas',
    title: 'Mudanças nesta página',
    body: (
      <P>
        A data no topo mostra a última atualização. Se uma mudança importante pedir alguma atitude sua, o app avisa quando
        você entrar.
      </P>
    ),
  },
]

export function PrivacyScreen() {
  return (
    <LegalPage
      page="privacidade"
      title="Privacidade"
      updated={{ label: 'Atualizada em', date: PRIVACY_UPDATED_AT }}
      summary={PRIVACY_SUMMARY}
      sections={PRIVACY_SECTIONS}
    />
  )
}

const TERMS_SUMMARY: Array<[string, string]> = [
  ['O que é', 'Um app gratuito que anota as contas, calcula quem deve a quem e monta o Pix.'],
  ['O dinheiro', 'Os pagamentos são entre vocês, no app do banco. O Racha não recebe nem garante pagamento.'],
  ['Quem pode', 'Conta só para quem tem 18 anos ou mais. Quem tem menos participa pelo nome, sem conta.'],
  ['O combinado', 'Valores verdadeiros e respeito com as pessoas. Abuso pode tirar a conta de alguém.'],
]

const TERMS_SECTIONS: Section[] = [
  {
    id: 'o-que-e',
    title: 'O que é o Racha',
    body: (
      <>
        <P>
          Um app gratuito para dividir contas entre amigos: cada pessoa lança o que pagou, o Racha mostra quem deve quanto a
          quem e monta o Pix de cada pagamento.
        </P>
        <P>
          Ao criar uma conta, você concorda com estes termos. A{' '}
          <TextLink to="/privacidade">política de privacidade</TextLink> explica o que acontece com os seus dados.
        </P>
      </>
    ),
  },
  {
    id: 'dinheiro',
    title: 'O Racha não movimenta dinheiro',
    body: (
      <P>
        Os pagamentos são feitos por vocês, no app do banco de cada um. O Racha não recebe, não guarda e não transfere
        dinheiro, não cobra ninguém e não garante que alguém pague. Os saldos saem do que as pessoas lançam: antes de
        pagar, confira o valor e o nome de quem recebe no app do banco.
      </P>
    ),
  },
  {
    id: 'quem-pode',
    title: 'Quem pode criar uma conta',
    body: (
      <P>
        Pessoas com 18 anos ou mais. Quem tem menos pode participar de um racha como pessoa sem conta, pelo nome que alguém
        digitar, e acompanhar pelo link de consulta. A conta é pessoal: cuide do acesso ao seu e-mail, porque é por ele que
        se entra.
      </P>
    ),
  },
  {
    id: 'combinado',
    title: 'O que você combina ao usar',
    body: (
      <List>
        <li>Lançar valores e pagamentos verdadeiros.</li>
        <li>Usar o nome das pessoas com respeito e só pôr num racha quem está mesmo dividindo a conta.</li>
        <li>Passar o convite e o link de consulta só para quem está no racha.</li>
        <li>Não usar o Racha para assédio, ameaça, cobrança abusiva, golpe ou qualquer coisa ilegal.</li>
        <li>Não tentar invadir, sobrecarregar ou atrapalhar o app.</li>
      </List>
    ),
  },
  {
    id: 'abuso',
    title: 'Se alguém abusar',
    body: (
      <P>
        Escreva para <ContactLink /> contando o que aconteceu. Quem descumprir estes termos pode ter o que lançou apagado ou
        a conta suspensa ou excluída. Quando der, a pessoa recebe um aviso antes, com o motivo.
      </P>
    ),
  },
  {
    id: 'garantias',
    title: 'Sem garantias',
    body: (
      <P>
        O Racha é oferecido de graça, do jeito que está. Ele pode ter erros, ficar fora do ar ou mudar. Os acertos de
        dinheiro são entre as pessoas do racha, e o Racha não responde por eles nem por um pagamento feito para a pessoa
        errada. Nada nestes termos tira direitos que a lei garante a você.
      </P>
    ),
  },
  {
    id: 'se-parar',
    title: 'Se o Racha parar',
    body: (
      <P>
        Se o Racha for encerrado, o app avisa com pelo menos 15 dias de antecedência, para dar tempo de acertar as contas e
        baixar os seus dados.
      </P>
    ),
  },
  {
    id: 'mudancas',
    title: 'Mudanças nestes termos',
    body: (
      <P>
        A data no topo mostra a última atualização. Se uma mudança importante pedir alguma atitude sua, o app avisa quando
        você entrar.
      </P>
    ),
  },
  {
    id: 'lei-e-contato',
    title: 'Lei e contato',
    body: (
      <P>
        Estes termos seguem as leis do Brasil. O Racha é mantido por <ControllerName />, pessoa física. Dúvidas e pedidos:{' '}
        <ContactLink />.
      </P>
    ),
  },
]

export function TermsScreen() {
  return (
    <LegalPage
      page="termos"
      title="Termos de uso"
      updated={{ label: 'Atualizados em', date: TERMS_UPDATED_AT }}
      summary={TERMS_SUMMARY}
      sections={TERMS_SECTIONS}
    />
  )
}
