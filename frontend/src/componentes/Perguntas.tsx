import { Link } from 'react-router'
import { fontes } from '../fontes'

export function Perguntas() {
  return (
    <section className="secao perguntas" aria-labelledby="perguntas">
      <h2 id="perguntas">Perguntas frequentes</h2>
      <details>
        <summary>Como saber se os juros do meu financiamento estão acima da média?</summary>
        <p>
          Escolha o tipo de crédito e digite a taxa mensal no simulador acima. A consulta rápida usa a média disponível para a modalidade.
          Para comparar com o mês em que contratou o crédito, use o <Link to="/contrato">Raio-X do contrato</Link>.
          Consulte também as <a href={fontes.taxas}>taxas por instituição no Banco Central</a>.
        </p>
      </details>
      <details>
        <summary>O que é o Custo Efetivo Total (CET)?</summary>
        <p>
          O CET reúne em uma taxa o custo do crédito, incluindo juros, tarifas, impostos e outras despesas.
          Duas propostas com juros iguais podem ter custos diferentes. Veja a <a href={fontes.cet}>explicação do Banco Central</a>.
        </p>
      </details>
      <details>
        <summary>Juros acima da média são abusivos?</summary>
        <p>
          A diferença, sozinha, não basta para concluir que houve abuso. As condições de cada contrato importam.
          Veja o <a href={fontes.stj}>entendimento da Terceira Turma do Superior Tribunal de Justiça</a>.
        </p>
      </details>
      <details>
        <summary>Como vocês calculam a diferença em reais?</summary>
        <p>
          Simulamos a parcela com a taxa média da modalidade, mantendo o valor financiado e os vencimentos.
          Se a parcela contratada for maior, multiplicamos a diferença pelo número de parcelas.
          Veja um <Link to="/metodologia">exemplo com todos os valores</Link>.
        </p>
      </details>
      <details>
        <summary>O que acontece com os dados do meu PDF?</summary>
        <p>
          Com sua autorização, uma IA externa lê o documento. O sistema tenta ocultar dados pessoais no texto,
          mas pode deixar informações visíveis. Em PDFs escaneados, a IA pode receber todas as páginas sem essa proteção.
          Confira os prazos e as condições na <Link to="/privacidade">Política de Privacidade</Link>.
        </p>
      </details>
      <details>
        <summary>Preciso pagar ou criar uma conta?</summary>
        <p>Não. O uso é gratuito e dispensa cadastro. Você pode <Link to="/contrato">testar com um contrato fictício</Link> sem enviar seu PDF.</p>
      </details>
      <details>
        <summary>Como funciona a portabilidade de crédito?</summary>
        <p>
          É a transferência da dívida para outra instituição. O site simula alternativas.
          Para solicitar a transferência, procure a instituição para a qual quer levar a dívida.
          Veja <a href={fontes.portabilidade}>como pedir a portabilidade segundo o Banco Central</a>.
        </p>
      </details>
    </section>
  )
}
