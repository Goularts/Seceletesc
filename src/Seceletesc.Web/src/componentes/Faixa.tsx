import type { Resultado } from '../api/http';
import type { Ambiente } from '../api/tipos';
import { TextoExterno } from './base';

/** Faixa fixa do topo. O texto vem de GET /laboratorio/ambiente; sem confirmação do servidor, a faixa diz isso. */
export function Faixa({ ambiente }: { ambiente: Resultado<Ambiente> | null }) {
  if (!ambiente) {
    return <div className="faixa faixa-pendente" role="banner">SANDBOX — LABORATÓRIO · confirmando o ambiente com o servidor…</div>;
  }
  if (!ambiente.ok || ambiente.dados?.laboratorio !== true) {
    return (
      <div className="faixa faixa-erro" role="banner">
        AMBIENTE NÃO CONFIRMADO COMO LABORATÓRIO · {ambiente.ok ? 'o servidor não se declarou laboratório' : <TextoExterno texto={ambiente.mensagem} />}
      </div>
    );
  }
  const a = ambiente.dados;
  return (
    <div className="faixa" role="banner" data-testid="faixa-sandbox">
      <strong>SANDBOX — LABORATÓRIO</strong>
      <span>motor: <TextoExterno texto={a.motor} /></span>
      <span>transporte: <TextoExterno texto={a.transporte} /></span>
      <span className="faixa-aviso"><TextoExterno texto={a.aviso} /></span>
    </div>
  );
}
