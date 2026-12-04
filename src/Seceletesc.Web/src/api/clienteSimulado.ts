import { chamar, type Resultado } from './http';
import type { CaixaCliente } from './tipos';

/**
 * Cliente HTTP da janela do cliente simulado (decisão 57). Usa SÓ o token da sessão de cliente, no cabeçalho
 * X-Sessao-Cliente. Não recebe nem conhece a chave do usuário: é outro objeto, sem acesso ao cliente operacional.
 */
export class ApiClienteSimulado {
  readonly #token: string;

  constructor(token: string) {
    this.#token = token;
  }

  #cab(): Record<string, string> {
    return { 'X-Sessao-Cliente': this.#token };
  }

  mensagens(sinal?: AbortSignal): Promise<Resultado<CaixaCliente>> {
    return chamar<CaixaCliente>('/laboratorio/cliente/mensagens', this.#cab(), { sinal });
  }

  enviar(texto: string): Promise<Resultado<{ id: string }>> {
    return chamar<{ id: string }>('/laboratorio/cliente/mensagens', this.#cab(), { metodo: 'POST', corpo: { texto } });
  }

  encerrar(): Promise<Resultado<void>> {
    return chamar<void>('/laboratorio/cliente/sessao', this.#cab(), { metodo: 'DELETE' });
  }
}

export const TAMANHO_MAXIMO_TEXTO_CLIENTE = 1000;
