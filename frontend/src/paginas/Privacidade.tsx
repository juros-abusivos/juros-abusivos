import { Link } from 'react-router'

export function Privacidade() {
  return (
    <article className="coluna privacidade">
      <h1>Política de Privacidade</h1>
      <p className="apoio">Última atualização em <time dateTime="2026-12-12">12 de dezembro de 2026</time>.</p>

      <section className="secao">
        <h2>Quem somos</h2>
        <p>O Juro Abusivo? é uma ferramenta gratuita e de código aberto que ajuda pessoas a compreender os custos de seus contratos de crédito.</p>
        <p>
          O responsável pelo tratamento dos dados pessoais é <strong>Saulo Miranda Silva</strong>, disponível pelo e-mail{' '}
          <a href="mailto:dev.saulo.silva@gmail.com">dev.saulo.silva@gmail.com</a>.
          Você pode utilizar esse endereço para tirar dúvidas sobre privacidade e exercer seus direitos previstos na LGPD.
        </p>
      </section>

      <section className="secao">
        <h2>Quais dados utilizamos e para quê</h2>
        <ul>
          <li>Contratos e faturas em PDF para identificar os dados necessários à análise.</li>
          <li>Valores, taxas, parcelas e encargos para calcular custos, comparar juros e preparar documentos.</li>
          <li>Renda, despesas e dívidas para simular um plano de pagamento.</li>
          <li>Mensagens que você cola em “É golpe?” para identificar sinais de fraude. Essa análise ocorre no servidor, sem IA.</li>
          <li>Endereço IP para controlar o limite de envios por hora e evitar uso excessivo da leitura por IA.</li>
        </ul>
        <p>Para consultar dados públicos do Banco Central, usamos a modalidade de crédito e o período da consulta. Não enviamos seu PDF ao Banco Central.</p>
      </section>

      <section className="secao">
        <h2>Como utilizamos inteligência artificial</h2>
        <p>
          Com sua autorização, enviamos à Anthropic o texto extraído do contrato ou das faturas.
          Antes do envio, o sistema procura e substitui dados pessoais que reconhece, como nome, CPF, endereço, telefone e e-mail.
          O mascaramento pode falhar em formatos desconhecidos. Valores, taxas, datas e informações como renda podem continuar no texto.
        </p>
        <p>
          <strong>PDFs escaneados.</strong> Quando não conseguimos extrair texto suficiente, podemos enviar o arquivo inteiro para leitura como imagem.
          Nesse caso, o mascaramento de texto não se aplica e os dados pessoais nas páginas ficam visíveis para a IA.
        </p>
        <p>Você confere os valores antes da análise. Nosso sistema faz os cálculos. Para experimentar a ferramenta sem enviar documentos pessoais, use os exemplos fictícios.</p>
      </section>

      <section className="secao">
        <h2>Onde os dados ficam armazenados</h2>
        <p>
          Nossa aplicação não mantém cópias permanentes dos PDFs nem um histórico de suas análises no servidor.
          Durante o processamento, podem existir arquivos temporários. O controle de envios por IP usa contadores em memória com janelas de uma hora.
        </p>
        <p>
          O navegador mantém dados do contrato, faturas, análises e plano de pagamento durante a sessão da aba.
          Eles sobrevivem à atualização da página e normalmente são apagados ao fechar a aba.
          O nome e o CPF digitados para completar os documentos ficam apenas na tela, sem envio ao servidor.
        </p>
      </section>

      <section className="secao">
        <h2>Compartilhamento e transferência internacional</h2>
        <p>
          A Anthropic informa que <a href="https://privacy.claude.com/en/articles/7996890-where-are-your-servers-located-do-you-host-your-models-on-eu-servers">armazena dados nos Estados Unidos</a> e
          pode processá-los em outros países. Sua <a href="https://privacy.claude.com/en/articles/7996866-how-long-do-you-store-my-organization-s-data">política de retenção</a> prevê
          a exclusão dos dados enviados e das respostas da API em até 30 dias, com exceções por exigência legal, aplicação das regras de uso ou condições contratuais específicas.
        </p>
        <p>
          O <a href="https://render.com/privacy">Render</a> hospeda a aplicação e a <a href="https://www.cloudflare.com/privacypolicy/">Cloudflare</a> fornece
          infraestrutura de rede e proteção de acesso. Esses serviços podem tratar dados técnicos de conexão conforme suas políticas e configurações.
        </p>
      </section>

      <section className="secao">
        <h2>Bases legais</h2>
        <p>
          Pedimos seu consentimento para a leitura por IA (art. 7º, I) e uma autorização específica e destacada
          para a transferência internacional com essa finalidade (art. 33, VIII).
          Você pode deixar de autorizar novos envios desmarcando as opções antes de selecionar o PDF.
        </p>
        <p>
          Para o controle de uso por IP, a base proposta é o legítimo interesse em prevenir abusos (art. 7º, IX).
          Para os cálculos solicitados, estão em avaliação o consentimento (art. 7º, I) e a execução de contrato ou de procedimentos preliminares a seu pedido, quando aplicável (art. 7º, V).
        </p>
      </section>

      <section className="secao">
        <h2>Cookies e rastreamento</h2>
        <p>A aplicação não utiliza ferramentas próprias de publicidade ou análise comportamental. Os fornecedores de infraestrutura podem realizar tratamentos técnicos conforme suas políticas de privacidade.</p>
      </section>

      <section className="secao">
        <h2>Seus direitos</h2>
        <p>
          Para confirmar o tratamento, pedir acesso, correção, informações sobre compartilhamento, exclusão quando aplicável ou revogar seu consentimento,
          escreva para <a href="mailto:dev.saulo.silva@gmail.com">dev.saulo.silva@gmail.com</a>.
          Como a aplicação não mantém um histórico permanente das análises, alguns dados podem já não estar disponíveis no momento do pedido.
        </p>
        <p>Consulte os demais direitos no artigo 18 da <a href="https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709compilado.htm">Lei Geral de Proteção de Dados Pessoais (LGPD)</a>.</p>
      </section>
      <Link to="/">Voltar ao início</Link>
    </article>
  )
}
