import { Link } from 'react-router'
import { arquivoAvaliacao, dadosAvaliacao, fontes, repositorio, versaoAvaliada } from '../fontes'

export function Metodologia() {
  return (
    <article className="coluna metodologia">
      <h1>Como calculamos os juros e testamos a ferramenta</h1>
      <p className="lead">
        Quanto você pagaria se a taxa de juros fosse a média do mercado? Para estimar essa diferença,
        mantemos o valor financiado e as datas das parcelas do seu contrato.
      </p>

      <section className="secao">
        <h2>Do PDF à comparação</h2>
        <ol>
          <li>
            <strong>Leitura.</strong> A inteligência artificial extrai os dados do PDF. Você confere e pode corrigir
            os valores antes da análise. Veja <Link to="/privacidade">como tratamos seus dados</Link>.
          </li>
          <li>
            <strong>Taxa de juros.</strong> O sistema calcula qual taxa mensal explica as parcelas fixas a partir do total financiado.
            Considera os dias corridos entre a emissão e cada vencimento.
          </li>
          <li>
            <strong>Custo Efetivo Total (CET).</strong> Para calcular o custo anual, usamos o valor que chegou a você ou ao vendedor do bem
            e as parcelas nas datas previstas. Assim, despesas financiadas, como tarifas e seguro, entram na conta.
            Entenda <a href={fontes.cet}>o que compõe o CET</a>.
          </li>
          <li>
            <strong>Referência.</strong> O Raio-X procura a média da modalidade no mês de emissão do contrato.
            O simulador da página inicial consulta o mês atual. Se faltar o dado exato, podemos usar a média anterior mais próxima disponível na base local.
          </li>
        </ol>
        <p>
          As médias mensais vêm do <a href="https://www3.bcb.gov.br/sgspub/">Sistema Gerenciador de Séries Temporais</a> do Banco Central.
          Para comparar instituições, consultamos as <a href={fontes.taxas}>taxas publicadas por banco e modalidade</a>.
        </p>
      </section>

      <section className="secao">
        <h2>Exemplo de financiamento de veículo</h2>
        <p>
          No <a href={`${arquivoAvaliacao}/dados/sinteticos/pdf/CTR-002.pdf`}>contrato fictício CTR-002</a>,
          o cliente tem 48 parcelas fixas. Veja como chegamos à diferença prevista para todo o contrato.
        </p>
        <dl className="conta-exemplo painel">
          <div><dt>Parcela do contrato</dt><dd>R$ 2.480,66</dd></div>
          <div><dt>Parcela com a taxa média</dt><dd>R$ 1.729,70</dd></div>
          <div><dt>Diferença por parcela</dt><dd>R$ 750,96</dd></div>
          <div><dt>Diferença em 48 parcelas</dt><dd>R$ 36.046,08</dd></div>
        </dl>
        <p>
          Se a parcela contratada for igual ou menor que a simulada, o valor acima da média é zero.
          A diferença é uma estimativa. Não representa reembolso ou economia garantida.
          Confira o <a href={`${arquivoAvaliacao}/dados/sinteticos/gabarito/CTR-002.json`}>gabarito do exemplo</a>.
        </p>
        <p>
          A média é uma referência, não um teto legal. Uma taxa maior, por si só, não comprova abuso.
          Consulte a <a href={fontes.stj}>decisão comentada pelo STJ</a>.
        </p>
      </section>

      <section className="secao">
        <h2>O que os testes mediram</h2>
        <p>
          Em <time dateTime="2026-11">novembro de 2026</time>, a equipe avaliou 30 contratos fictícios
          e repetiu a leitura de cinco deles em versões escaneadas com o modelo <code>claude-haiku-5-5</code>.
          A avaliação foi interna e não mede o desempenho em contratos reais ou faturas de cartão.
        </p>
        <ul>
          <li><a href={`${arquivoAvaliacao}/docs/avaliacao-extracao.md`}>Contratos com texto</a> — 593 de 593 campos corretos.</li>
          <li><a href={`${arquivoAvaliacao}/docs/avaliacao-escaneados.md`}>Versões escaneadas</a> — 102 de 102 campos corretos.</li>
          <li><a href={`${arquivoAvaliacao}/docs/avaliacao.md`}>Cálculos e pontos de atenção</a> — 28 de 28 sinais esperados, sem alertas extras.</li>
        </ul>
        <p>
          Comparamos cada campo com o gabarito. Campos vazios dos dois lados ficam fora da contagem.
          Para números, aceitamos diferenças de até 0,011. Para textos como o nome do banco, ignoramos acentos e pontuação
          e aceitamos que um texto contenha o outro. Consulte as <a href={`${arquivoAvaliacao}/backend/src/JuroAbusivo.Core/Sinteticos/ComparadorExtracao.cs`}>regras de comparação</a>.
        </p>
        <p>
          Os <a href={`${arquivoAvaliacao}/README.md#resultados-medidos`}>498 testes automatizados daquela versão</a> verificavam o funcionamento do código.
          Essa contagem é independente da precisão da leitura. Veja as <a href={`${repositorio}/actions/workflows/ci.yml`}>execuções recentes no GitHub Actions</a>.
        </p>
      </section>

      <section className="secao">
        <h2>Como reproduzir a avaliação</h2>
        <p>
          Compare os <a href={`${dadosAvaliacao}/pdf`}>PDFs com texto</a> e as <a href={`${dadosAvaliacao}/pdf_escaneado`}>versões escaneadas</a> com
          os <a href={`${dadosAvaliacao}/gabarito`}>gabaritos</a>. Para testar os cálculos sem usar IA, baixe a{' '}
          <a href={versaoAvaliada}>versão avaliada</a> e execute na pasta <code>backend</code> com o SDK .NET 10.
        </p>
        <pre><code>dotnet run --project tools/JuroAbusivo.Avaliacao</code></pre>
        <p>
          Para repetir também a leitura com IA, siga o <a href={`${arquivoAvaliacao}/docs/DESENVOLVIMENTO.md`}>guia de extração em lote</a>.
          Essa etapa depende de acesso ao modelo, pode gerar custos e os resultados podem variar.
        </p>
      </section>
      <Link className="botao" to="/contrato">Experimentar com um contrato fictício</Link>
    </article>
  )
}
