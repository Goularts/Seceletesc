import { describe, expect, it } from 'vitest';
import {
  PADRAO_EXIBICAO, assuntosParecidos, camposAlterados, chaveAssunto, definirTratamento, errosFormato, lerFormulario, montarConteudo, normalizar, rebasear, resumir,
  situacaoAssunto, termosJaPadrao, tratamentoDe, validadeMaximaPara,
} from '../util/politica';

const VIGENTE = {
  assuntosAutonomos: ['horario', 'endereco'],
  assuntosExigemHumano: [],
  classificacoesPermitidas: ['Publico'],
  textoAvisoTransferencia: 'Vou encaminhar sua mensagem para nossa equipe.',
  enviarConhecimentoClienteAoModelo: false,
  validadeMaximaDias: { Temporario: 30 },
  atrasoAvisoMinutos: 5,
  atrasoEscalonamentoMinutos: 15,
  validadeMensagemAutomaticaSegundos: 300,
  campoFuturo: { qualquer: 1 },
};

describe('política: leitura', () => {
  it('campo ausente mostra o padrão do backend (social e esclarecimento ligados, decisão 65)', () => {
    const f = lerFormulario({});
    expect(f).toEqual(PADRAO_EXIBICAO);
    expect(f.respostaSocialPermitida).toBe(true);
    expect(f.esclarecimentoPermitido).toBe(true);
    expect(f.classificacoesPermitidas).toEqual(['Publico']);
  });

  it('tipo errado e validade da mensagem <= 0 caem no padrão, como no backend', () => {
    const f = lerFormulario({ assuntosAutonomos: 'horario', validadeMensagemAutomaticaSegundos: 0, respostaSocialPermitida: 'nao' });
    expect(f.assuntosAutonomos).toEqual([]);
    expect(f.validadeMensagemAutomaticaSegundos).toBe(300);
    expect(f.respostaSocialPermitida).toBe(true);
  });
});

describe('política: publicação sobre o JSON vigente', () => {
  it('só os campos alterados mudam; campo desconhecido é preservado; ausente não tocado continua ausente', () => {
    const inicial = lerFormulario(VIGENTE);
    const editado = { ...inicial, assuntosAutonomos: [...inicial.assuntosAutonomos, 'processos'] };
    const c = montarConteudo(VIGENTE, inicial, editado);
    expect(c.assuntosAutonomos).toEqual(['horario', 'endereco', 'processos']);
    expect(c.campoFuturo).toEqual({ qualquer: 1 });
    expect('respostaSocialPermitida' in c).toBe(false);
    expect('esclarecimentoPermitido' in c).toBe(false);
    expect(c.textoAvisoTransferencia).toBe(VIGENTE.textoAvisoTransferencia);
  });

  it('INT e RES nunca são enviados (piso, invariante 25)', () => {
    const inicial = lerFormulario(VIGENTE);
    const editado = { ...inicial, classificacoesPermitidas: ['Publico', 'Interno', 'Restrito', 'Temporario'] };
    expect(montarConteudo(VIGENTE, inicial, editado).classificacoesPermitidas).toEqual(['Publico', 'Temporario']);
    expect(montarConteudo({ classificacoesPermitidas: ['Publico', 'Restrito'] }, inicial, inicial).classificacoesPermitidas).toEqual(['Publico']);
  });

  it('normaliza como o backend: aparado, sem vazios nem repetidos, e-mail minúsculo, CEP só dígitos', () => {
    const n = normalizar({
      ...PADRAO_EXIBICAO,
      assuntosAutonomos: [' horario ', '', 'horario', 'agenda'],
      emailsInstitucionais: [' Contato@Empresa.com.br', 'contato@empresa.com.br'],
      cepsInstitucionais: ['01310-100', ''],
    });
    expect(n.assuntosAutonomos).toEqual(['horario', 'agenda']);
    expect(n.emailsInstitucionais).toEqual(['contato@empresa.com.br']);
    expect(n.cepsInstitucionais).toEqual(['01310100']);
  });

  it('diferença só de forma (espaços, maiúsculas no e-mail, ordem) não conta como alteração', () => {
    const inicial = lerFormulario({ ...VIGENTE, emailsInstitucionais: ['a@empresa.com.br'] });
    const editado = { ...inicial, assuntosAutonomos: ['endereco ', 'horario', ''], emailsInstitucionais: ['A@Empresa.com.br'] };
    expect(camposAlterados(inicial, editado)).toEqual([]);
  });
});

describe('política: resumo', () => {
  it('marca o que amplia o que a IA faz ou o que sai da empresa', () => {
    const inicial = lerFormulario(VIGENTE);
    const editado = {
      ...inicial,
      assuntosAutonomos: [...inicial.assuntosAutonomos, 'processos'],
      classificacoesPermitidas: ['Publico', 'Cliente'],
      enviarConhecimentoClienteAoModelo: true,
      dominiosPermitidos: ['empresa.com.br'],
      esclarecimentoPermitido: false,
    };
    const r = resumir(inicial, editado);
    const amplia = Object.fromEntries(r.diferencas.map((d) => [d.campo, d.amplia]));
    expect(amplia).toEqual({
      assuntosAutonomos: true, classificacoesPermitidas: true, enviarConhecimentoClienteAoModelo: true, dominiosPermitidos: true,
      esclarecimentoPermitido: false,
    });
  });

  it('tirar assunto de "exige humano" ou remover termo adicional amplia', () => {
    const inicial = lerFormulario({ assuntosExigemHumano: ['precos'], termosCompromisso: ['imediato'] });
    const r = resumir(inicial, { ...inicial, assuntosExigemHumano: [], termosCompromisso: [] });
    expect(r.diferencas.every((d) => d.amplia)).toBe(true);
  });

  it('validade reduzida ou criada avisa que itens saem de uso; aumentada ou removida amplia', () => {
    const inicial = lerFormulario(VIGENTE);
    expect(resumir(inicial, { ...inicial, validadeMaximaDias: { Temporario: 10 } }).reduzValidade).toBe(true);
    expect(resumir(inicial, { ...inicial, validadeMaximaDias: { Temporario: 30, Cliente: 90 } }).reduzValidade).toBe(true);
    const maior = resumir(inicial, { ...inicial, validadeMaximaDias: { Temporario: 60 } });
    expect(maior.reduzValidade).toBe(false);
    expect(maior.diferencas[0].amplia).toBe(true);
    expect(resumir(inicial, { ...inicial, validadeMaximaDias: {} }).diferencas[0].amplia).toBe(true);
  });
});

describe('política: formato', () => {
  it('recusa faixas que o backend recusaria e nunca deixa enviar validade 0', () => {
    const base = lerFormulario(VIGENTE);
    expect(errosFormato(base)).toEqual([]);
    expect(errosFormato({ ...base, validadeMensagemAutomaticaSegundos: 0 })).toContain('validade da mensagem automática: de 30 a 3600 segundos');
    expect(errosFormato({ ...base, atrasoAvisoMinutos: 20 })).toContain('o aviso de atraso precisa ser menor ou igual ao encaminhamento');
    expect(errosFormato({ ...base, validadeMaximaDias: { Publico: 0 } })).toContain('validade máxima: de 1 a 3650 dias');
    expect(errosFormato({ ...base, cepsInstitucionais: ['123'] })).toContain('cada CEP institucional precisa ter 8 dígitos');
    expect(errosFormato({ ...base, atrasoAvisoMinutos: Number.NaN })).not.toEqual([]);
  });

  it('avisa assuntos iguais no uso (maiúsculas, acentos) dentro de uma lista ou entre as duas', () => {
    expect(assuntosParecidos({ ...PADRAO_EXIBICAO, assuntosAutonomos: ['Horário', 'horario'] })).toEqual([['Horário', 'horario']]);
    expect(assuntosParecidos({ ...PADRAO_EXIBICAO, assuntosAutonomos: ['precos'], assuntosExigemHumano: ['precos'] })).toEqual([['precos']]);
    expect(assuntosParecidos({ ...PADRAO_EXIBICAO, assuntosAutonomos: ['horario', 'endereco'] })).toEqual([]);
  });
});

describe('política: conflito de versão', () => {
  it('reaplica só os campos do rascunho sobre a versão nova e aponta os que os dois mudaram', () => {
    const antiga = lerFormulario(VIGENTE);
    const nova = lerFormulario({ ...VIGENTE, assuntosExigemHumano: ['boletos'], textoAvisoTransferencia: 'Outro aviso.' });
    const rascunho = { ...antiga, assuntosAutonomos: ['horario', 'endereco', 'processos'], textoAvisoTransferencia: 'Meu aviso.' };
    const { form, conflitantes } = rebasear(antiga, nova, rascunho);
    expect(form.assuntosExigemHumano).toEqual(['boletos']);
    expect(form.assuntosAutonomos).toEqual(['horario', 'endereco', 'processos']);
    expect(form.textoAvisoTransferencia).toBe('Meu aviso.');
    expect(conflitantes).toEqual(['textoAvisoTransferencia']);
  });

  it('aviso de encaminhamento alterado é destacado como "muda o que o cliente recebe"', () => {
    const inicial = lerFormulario(VIGENTE);
    const [d] = resumir(inicial, { ...inicial, textoAvisoTransferencia: '' }).diferencas;
    expect(d).toMatchObject({ campo: 'textoAvisoTransferencia', amplia: false, mudaCliente: true });
  });

  it('termo adicional que já é padrão é apontado', () => {
    expect(termosJaPadrao({ ...PADRAO_EXIBICAO, termosCompromisso: ['garantido', 'imediato'] }, ['garantido', 'amanha'])).toEqual(['garantido']);
  });
});

describe('QA Lote 01: funções puras', () => {
  it('aviso de encaminhamento: ausente = ligado; desligar muda o que o cliente recebe sem ampliar', () => {
    const a = lerFormulario({});
    expect(a.enviarAvisoTransferencia).toBe(true);
    const r = resumir(a, { ...a, enviarAvisoTransferencia: false });
    expect(r.diferencas).toEqual([expect.objectContaining({ campo: 'enviarAvisoTransferencia', amplia: false, mudaCliente: true })]);
    expect(lerFormulario({ enviarAvisoTransferencia: false }).enviarAvisoTransferencia).toBe(false);
  });

  it('tratamento do assunto: exige humano prevalece; mudar em lote não duplica e compara sem acento', () => {
    const f = { ...lerFormulario({}), assuntosAutonomos: ['Horário', 'precos'], assuntosExigemHumano: ['desconto'] };
    expect(tratamentoDe(f, 'horario')).toBe('autonomo');
    expect(tratamentoDe(f, 'DESCONTO')).toBe('humano');
    expect(tratamentoDe(f, 'outro')).toBe('fora');
    const g = definirTratamento(f, ['horario', 'desconto'], 'humano');
    expect(g.assuntosAutonomos).toEqual(['precos']);
    expect(g.assuntosExigemHumano).toEqual(['horario', 'desconto']);
    expect(definirTratamento(g, ['horario', 'desconto'], 'fora').assuntosExigemHumano).toEqual([]);
  });

  it.each([
    ['Horário', 'horario'], ['  Informações   de processos ', 'informacoes de processos'], ['Ｈｏｒáｒｉｏ', 'horario'],
    ['Açúcar e Pão', 'acucar e pao'], ['endereço da clínica', 'endereco da clinica'], ['ﬁnanceiro', 'financeiro'],
    ['CONVÊNIOS', 'convenios'], ['Sábados heqvoxaj', 'sabados heqvoxaj'],
  ])('paridade com a chave do backend (mesmos casos do teste do backfill): %s', (nome, chave) => {
    expect(chaveAssunto(nome)).toBe(chave);
  });

  it('chave do assunto ignora largura total e invisíveis, como o backend', () => {
    expect(chaveAssunto('Ｈｏｒáｒｉｏ')).toBe('horario');
    expect(chaveAssunto('hora​rio')).toBe('horario');
  });

  it('situação do assunto (QA-03): sem item aprovado utilizável não é utilizável; exige humano prevalece', () => {
    const aprovado = { status: 'Aprovado', avisosUsoIa: ['assunto_nao_autonomo'] };
    expect(situacaoAssunto('autonomo', [aprovado])).toBe('autorizado');
    expect(situacaoAssunto('fora', [aprovado])).toBe('depende_autorizacao');
    expect(situacaoAssunto('humano', [aprovado])).toBe('exige_humano');
    expect(situacaoAssunto('autonomo', [{ status: 'Rev' }])).toBe('inutilizavel');
    expect(situacaoAssunto('autonomo', [{ status: 'Aprovado', expirado: true }])).toBe('inutilizavel');
    expect(situacaoAssunto('autonomo', [{ status: 'Aprovado', avisosUsoIa: ['validade_acima_da_politica'] }])).toBe('inutilizavel');
  });

  it('validade máxima: o menor prazo das classificações; sem prazo próprio = sem limite', () => {
    const agora = new Date('2026-12-16T00:00:00Z');
    expect(validadeMaximaPara(['Temporario', 'Cliente'], { Temporario: 30, Cliente: 7 }, agora)!.toISOString()).toBe('2026-12-23T00:00:00.000Z');
    expect(validadeMaximaPara(['Publico'], { Temporario: 30 }, agora)).toBeNull();
  });

  it('nome de assunto com vírgula é erro de formato', () => {
    expect(errosFormato({ ...lerFormulario({}), assuntosAutonomos: ['horario, precos'] })).toContain('nome de assunto com vírgula (cada assunto é uma etiqueta)');
  });
});

describe('domínio de infraestrutura compartilhada (revisão final do lote 04)', () => {
  it('recusa o provedor e qualquer subdomínio dele; aceita o domínio próprio', async () => {
    const { problemaDominio } = await import('../util/politica');
    const infra = ['amazonaws.com', 'windows.net'];
    expect(problemaDominio('s3.us-east-1.amazonaws.com', [], infra)).toMatch(/infraestrutura compartilhada/);
    expect(problemaDominio('conta.blob.core.windows.net', [], infra)).toMatch(/infraestrutura compartilhada/);
    expect(problemaDominio('amazonaws.com', [], infra)).toMatch(/infraestrutura compartilhada/);
    expect(problemaDominio('clinica-aurora.com.br', ['com.br'], infra)).toBeNull();
  });
});
