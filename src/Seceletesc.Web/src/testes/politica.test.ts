import { describe, expect, it } from 'vitest';
import {
  PADRAO_EXIBICAO, assuntosParecidos, camposAlterados, errosFormato, lerFormulario, montarConteudo, normalizar, rebasear, resumir, termosJaPadrao,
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
