import { describe, expect, it } from 'vitest';
import { TEXTO_AVISO_USO, abrangenciaTexto, avisosDeUso, ehAmpliacao, situacaoDe } from '../telas/Conhecimento';
import { ESCOPOS, type PermissoesConhecimento, type ResumoConhecimento, type ResumoConversa } from '../api/tipos';

// QA-02: situação, abrangência por extenso e destaque de ampliação na tela de conhecimento.

const item = (p: Partial<ResumoConhecimento>) => ({ status: 'Aprovado', expirado: false, precisaReavaliacao: false, ...p }) as ResumoConhecimento;
const CONVERSA = '3bfb1846-56c7-4364-a584-ab82d5cbe9a8';
const CLIENTE = '5ede55b9-4307-4bbb-942b-060b0063b8cb';
const conversas = [
  { id: CONVERSA, clienteId: CLIENTE, waIdCliente: '550000449651', apelidoCliente: 'Dona Maria', numeroEmpresa: 'lab-aaa' },
  // linha com telefone oculto (decisão 53): sem clienteId, nunca resolve abrangência
  { id: 'oculta', clienteId: null, waIdCliente: '5500****9651', apelidoCliente: null, numeroEmpresa: 'lab-aaa' },
] as unknown as ResumoConversa[];
const perm = (p: Partial<PermissoesConhecimento>): PermissoesConhecimento =>
  ({ classificacoes: [], escopoTipo: null, escopoRef: null, validoAte: null, escopoNumero: null, ...p });

describe('aviso de uso pela IA (A6)', () => {
  it('aprovado que a IA não usa não aparece como em uso e diz o motivo', () => {
    const c = item({ avisosUsoIa: ['assunto_nao_autonomo', 'classificacao_nao_permitida'] });
    expect(situacaoDe(c).emUso).toBe(false);
    expect(situacaoDe(c).rotulo).toBe('aprovado · a IA não usa');
    expect(avisosDeUso(c).map((a) => TEXTO_AVISO_USO[a])).toEqual([
      'o assunto não está entre os que a IA responde sozinha (Políticas)',
      'a classificação não é liberada para resposta automática (Políticas)',
    ]);
  });

  it('códigos desconhecidos ou de status não viram aviso', () => {
    expect(avisosDeUso(item({ avisosUsoIa: ['aguarda_aprovacao', '<script>'] }))).toEqual([]);
    expect(situacaoDe(item({ avisosUsoIa: [] })).emUso).toBe(true);
  });
});

describe('situação da configuração', () => {
  it('em uso só se aprovada, dentro da validade e sem reavaliação', () => {
    expect(situacaoDe(item({})).emUso).toBe(true);
    expect(situacaoDe(item({ expirado: true })).emUso).toBe(false);
    expect(situacaoDe(item({ precisaReavaliacao: true })).emUso).toBe(false);
    expect(situacaoDe(item({ status: 'Rev' })).rotulo).toContain('não é usado');
  });

  it('rejeitado e revogado aparecem como arquivados, nunca em uso', () => {
    for (const status of ['Rejeitado', 'Revogado']) {
      const s = situacaoDe(item({ status }));
      expect(s.emUso).toBe(false);
      expect(s.rotulo).toContain('arquivado');
    }
  });
});

describe('abrangência', () => {
  it('Proposta não é oferecida (decisão 18)', () => {
    expect(ESCOPOS).not.toContain('Proposta');
  });

  it('cliente aparece pelo apelido e número, com o ID controle', () => {
    const t = abrangenciaTexto('Cliente', CLIENTE, 'lab-aaa', conversas);
    expect(t).toContain('Dona Maria');
    expect(t).toContain('ID controle lab-aaa');
    expect(t).not.toContain(CLIENTE);
  });

  it('referência fora das conversas visíveis não é resolvida nem mostra o id', () => {
    const outro = '0d5a3f39-1f0d-4d4b-9a51-2b7a8d1e6c11';
    expect(abrangenciaTexto('Cliente', outro, 'lab-aaa', conversas)).toContain('fora da sua visão');
    expect(abrangenciaTexto('Atendimento', 'oculta', null, conversas)).toContain('fora da sua visão');
    expect(abrangenciaTexto('Cliente', outro, 'lab-aaa', conversas)).not.toContain(outro);
  });
});

describe('ampliação em relação à origem', () => {
  const origem = perm({ escopoTipo: 'Atendimento', escopoRef: CONVERSA });
  it('mesma conversa não é ampliação', () => expect(ehAmpliacao(origem, perm({ escopoTipo: 'Atendimento', escopoRef: CONVERSA }))).toBe(false));
  it('conversa → cliente ou empresa é ampliação', () => {
    expect(ehAmpliacao(origem, perm({ escopoTipo: 'Cliente', escopoRef: CLIENTE, escopoNumero: 'lab-aaa' }))).toBe(true);
    expect(ehAmpliacao(origem, perm({ escopoTipo: 'Empresa' }))).toBe(true);
  });
  it('trocar a conversa ou o número também é destacado', () => {
    expect(ehAmpliacao(origem, perm({ escopoTipo: 'Atendimento', escopoRef: 'outra' }))).toBe(true);
    const cli = perm({ escopoTipo: 'Cliente', escopoRef: CLIENTE, escopoNumero: 'lab-aaa' });
    expect(ehAmpliacao(cli, perm({ ...cli, escopoNumero: 'lab-bbb' }))).toBe(true);
  });
});
