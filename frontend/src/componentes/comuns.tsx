import { useEffect, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { api, type Gravidade, type Saude, type Sinal } from '../api'

export function Erro({ erro }: { erro: string | null }) {
  return erro ? <p className="erro" role="alert">{erro}</p> : null
}

export function Carregando({ texto = 'Calculando…' }: { texto?: string }) {
  return <p className="carregando" role="status">{texto}</p>
}

export function Avisos({ avisos }: { avisos: string[] }) {
  if (avisos.length === 0) return null
  return <ul className="avisos">{avisos.map(a => <li key={a}>{a}</li>)}</ul>
}

export function Passos({ atual, nomes }: { atual: number; nomes: string[] }) {
  return (
    <ol className="passos" aria-label="Etapas">
      {nomes.map((n, i) => (
        <li key={n} data-n={i + 1} aria-current={i === atual ? 'step' : undefined}>{n}</li>
      ))}
    </ol>
  )
}

/** Roda uma chamada assíncrona com estado de carregamento e erro. */
export function useChamada() {
  const [carregando, setCarregando] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  async function rodar<T>(f: () => Promise<T>): Promise<T | undefined> {
    setErro(null)
    setCarregando(true)
    try {
      return await f()
    } catch (e) {
      setErro(e instanceof Error ? e.message : String(e))
      return undefined
    } finally {
      setCarregando(false)
    }
  }
  return { carregando, erro, rodar, setErro }
}

// ---------------------------------------------------------------- sinais

export const TITULO_SINAL: Record<string, string> = {
  taxa_1_5x_media: 'Taxa bem acima da média',
  taxa_2x_media: 'Taxa o dobro da média',
  taxa_3x_media: 'Taxa o triplo da média',
  acima_teto_inss: 'Acima do teto do INSS',
  taxa_efetiva_divergente: 'A parcela não fecha com a taxa declarada',
  cet_declarado_menor_que_real: 'Custo total maior que o declarado',
  capitalizacao_nao_pactuada: 'Juros compostos sem cláusula',
  iof_acima_do_legal: 'IOF acima do previsto',
  seguro_sem_opcao: 'Seguro embutido sem opção de recusar',
  titulo_capitalizacao_embutido: 'Título de capitalização embutido',
  servico_acessorio_embutido: 'Serviço extra embutido',
  avaliacao_sem_laudo: 'Avaliação do bem sem laudo',
  avaliacao_em_zero_km: 'Avaliação cobrada em carro 0 km',
  cadastro_cliente_existente: 'Tarifa de cadastro para quem já era cliente',
  margem_consignavel_excedida: 'Parcela acima da margem consignável',
  teto_rotativo_ultrapassado: 'Encargos acima do teto do rotativo',
  padrao_vulnerabilidade: 'Uso frequente de crédito caro',
}

const NOME_GRAVIDADE: Record<Gravidade, string> = { alta: 'importante', media: 'atenção', baixa: 'informativo' }

/** Que documento resolve cada sinal. */
export const ACAO_SINAL: Record<string, { rotulo: string; para: string }> = {
  seguro_sem_opcao: { rotulo: 'Pedir o cancelamento do seguro', para: '/documento?tipo=cancelamento_seguro' },
  avaliacao_sem_laudo: { rotulo: 'Pedir o estorno da tarifa', para: '/documento?tipo=estorno_tarifa' },
  avaliacao_em_zero_km: { rotulo: 'Pedir o estorno da tarifa', para: '/documento?tipo=estorno_tarifa' },
  cadastro_cliente_existente: { rotulo: 'Pedir o estorno da tarifa', para: '/documento?tipo=estorno_tarifa' },
  titulo_capitalizacao_embutido: { rotulo: 'Pedir o estorno do título', para: '/documento?tipo=estorno_tarifa' },
  servico_acessorio_embutido: { rotulo: 'Pedir o estorno do serviço', para: '/documento?tipo=estorno_tarifa' },
  cet_declarado_menor_que_real: { rotulo: 'Pedir a revisão do cálculo', para: '/documento?tipo=reclamacao_sac' },
  taxa_efetiva_divergente: { rotulo: 'Pedir a revisão do cálculo', para: '/documento?tipo=reclamacao_sac' },
  iof_acima_do_legal: { rotulo: 'Pedir a revisão do cálculo', para: '/documento?tipo=reclamacao_sac' },
  capitalizacao_nao_pactuada: { rotulo: 'Pedir a revisão do cálculo', para: '/documento?tipo=reclamacao_sac' },
  acima_teto_inss: { rotulo: 'Pedir a revisão do cálculo', para: '/documento?tipo=reclamacao_sac' },
  margem_consignavel_excedida: { rotulo: 'Pedir a revisão do cálculo', para: '/documento?tipo=reclamacao_sac' },
  teto_rotativo_ultrapassado: { rotulo: 'Contestar os encargos', para: '/documento?tipo=contestacao_cartao' },
}

export function ListaSinais({ sinais, comAcoes = true }: { sinais: Sinal[]; comAcoes?: boolean }) {
  if (sinais.length === 0) return <p>Nenhum ponto de atenção encontrado nas regras que verificamos.</p>
  const ordem: Record<Gravidade, number> = { alta: 0, media: 1, baixa: 2 }
  return (
    <ul className="sinais">
      {[...sinais].sort((a, b) => ordem[a.gravidade] - ordem[b.gravidade]).map(s => {
        const acao = comAcoes ? ACAO_SINAL[s.codigo] : undefined
        return (
          <li key={s.codigo} className={`sinal sinal--${s.gravidade}`}>
            <h3>
              <mark>{TITULO_SINAL[s.codigo] ?? s.codigo}</mark>
              <span className="gravidade">{NOME_GRAVIDADE[s.gravidade]}</span>
            </h3>
            <p>{s.explicacao}</p>
            <small>{s.base}</small>
            {acao && <Link className="botao botao--secundario acao" to={acao.para}>{acao.rotulo}</Link>}
          </li>
        )
      })}
    </ul>
  )
}

// O HTML pré-renderizado também começa com o envio bloqueado.
export function useLeituraPdf(documento: string): { liberado: boolean; demonstracao: boolean; aviso: ReactNode } {
  const [saude, setSaude] = useState<Saude | null>()
  const [tentativa, setTentativa] = useState(0)
  const [aceito, setAceito] = useState(false)
  const [transferencia, setTransferencia] = useState(false)

  useEffect(() => {
    let ativo = true
    api.saude().then(s => { if (ativo) setSaude(s) }).catch(() => { if (ativo) setSaude(null) })
    return () => { ativo = false }
  }, [tentativa])

  if (saude === undefined) {
    return { liberado: false, demonstracao: false, aviso: <Carregando texto="Verificando como o PDF será lido…" /> }
  }

  const demonstracao = saude?.modo_extracao === 'gabarito' && saude.llm_externo === false
  const local = saude?.modo_extracao === 'llm' && saude.llm_externo === false
  const externo = saude?.modo_extracao === 'llm' && saude.llm_externo === true && !!saude.provedor_llm
  if (saude?.ok !== true || !(demonstracao || local || externo)) {
    return {
      liberado: false,
      demonstracao: false,
      aviso: (
        <div className="consentimento" role="alert">
          <p>Não foi possível confirmar como o PDF será lido. O envio está bloqueado. Você pode usar os exemplos abaixo.</p>
          <button type="button" onClick={() => { setSaude(undefined); setTentativa(n => n + 1) }}>Tentar novamente</button>
        </div>
      ),
    }
  }

  if (demonstracao)
    return {
      liberado: true,
      demonstracao: true,
      aviso: (
        <div className="consentimento" role="note">
          <p>
            <strong>Versão de demonstração.</strong> Nesta versão pública, a leitura automática de PDF está desligada: use os exemplos
            abaixo. Os valores {documento} de exemplo vêm prontos, e todo o cálculo que você vê depois é feito de verdade.
          </p>
          {documento === 'do contrato' && (
            <p className="apoio" style={{ margin: 0 }}>
              A leitura com inteligência artificial foi medida à parte, nos 30 contratos de teste: 100% dos 593 campos lidos corretamente,
              e 100% dos 102 campos nas 5 versões escaneadas. Esses resultados valem apenas para os contratos fictícios testados.
            </p>
          )}
        </div>
      ),
    }

  if (local) return { liberado: true, demonstracao: false, aviso: null }
  const anthropic = saude.provedor_llm === 'Anthropic'
  return {
    liberado: aceito && transferencia,
    demonstracao: false,
    aviso: (
      <div className="consentimento" role="note">
        <p>
          <strong>Como lemos seu PDF.</strong> Antes de enviar o texto {documento} para {anthropic ? 'a Anthropic' : 'um serviço externo de inteligência artificial'},
          tentamos ocultar dados como CPF, telefone e e-mail. Algumas informações podem continuar visíveis.
          <strong> Se o PDF for escaneado, o arquivo inteiro poderá ser enviado sem mascaramento.</strong>
        </p>
        {anthropic && (
          <p>
            <strong>Seus dados serão transferidos para fora do Brasil.</strong> A Anthropic informa que armazena dados nos Estados Unidos e pode
            processá-los em outros países. O prazo padrão de retenção é de até 30 dias, salvo exceções previstas em suas políticas.
          </p>
        )}
        <p>Nossa aplicação não mantém uma cópia permanente do arquivo. Você pode utilizar os exemplos disponíveis sem enviar documentos pessoais.</p>
        <p><a href="/privacidade" target="_blank" rel="noopener noreferrer">Leia nossa Política de Privacidade</a></p>
        <label className="marcar">
          <input type="checkbox" checked={aceito} onChange={e => setAceito(e.target.checked)} />
          Entendi e autorizo o envio do documento para leitura por inteligência artificial.
        </label>
        <label className="marcar">
          <input type="checkbox" checked={transferencia} onChange={e => setTransferencia(e.target.checked)} />
          Autorizo especificamente a transferência internacional dos meus dados para essa finalidade.
        </label>
      </div>
    ),
  }
}
