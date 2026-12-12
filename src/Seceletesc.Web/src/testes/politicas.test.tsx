import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';

const CHAVE = 'chave-ficticia-politica';
const USUARIO = '383bc098-6125-4625-94a2-e9bcd03389ba';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';

const VIGENTE = {
  assuntosAutonomos: ['horario'], assuntosExigemHumano: [], classificacoesPermitidas: ['Publico'],
  textoAvisoTransferencia: 'Vou encaminhar sua mensagem para nossa equipe.', enviarConhecimentoClienteAoModelo: false,
  atrasoAvisoMinutos: 5, atrasoEscalonamentoMinutos: 15, validadeMensagemAutomaticaSegundos: 300, campoFuturo: true,
};

type Resposta = { status: number; corpo: unknown };

function servidor(papel: string, opcoes: { politica?: Resposta; puts?: Resposta[] } = {}) {
  const chamadas: { url: string; metodo: string; corpo?: unknown }[] = [];
  const puts = [...(opcoes.puts ?? [{ status: 200, corpo: { versao: 4, id: null, detalhe: null } }])];
  let versao = 3;
  const json = (s: number, b: unknown) => new Response(b === null ? null : JSON.stringify(b), { status: s });
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const metodo = init?.method ?? 'GET';
    chamadas.push({ url, metodo, corpo: init?.body ? JSON.parse(init.body as string) : undefined });
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel, limitacoes: [] });
    if (url === '/supervisao/politica/piso') return json(200, { classificacoesNuncaAutomaticas: ['Interno', 'Restrito'], termosCompromissoPadrao: ['garantido', 'amanha'] });
    if (url === '/supervisao/politica' && metodo === 'GET') {
      // Depois do 409, a versão nova traz uma mudança de outro administrador.
      const conteudo = versao === 5 ? { ...VIGENTE, assuntosExigemHumano: ['boletos'] } : VIGENTE;
      const p = opcoes.politica ?? { status: 200, corpo: { versao, conteudo } };
      return json(p.status, p.corpo);
    }
    if (url === '/supervisao/politica' && metodo === 'PUT') {
      const r = puts.shift() ?? { status: 500, corpo: null };
      if (r.status === 409) versao = 5;
      return json(r.status, r.corpo);
    }
    if (url.startsWith('/supervisao/conhecimento')) return json(200, [{ assunto: 'processos', status: 'Aprovado', expirado: false }, { assunto: 'sugestao-do-cliente', status: 'Rev', expirado: false }]);
    return json(404, null);
  }));
  return chamadas;
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

async function abrir(papelGuardado: string) {
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel: papelGuardado, nome: 'Perfil', chave: CHAVE });
  window.location.hash = '#/politicas';
  render(<App />);
  await screen.findByTestId('identidade');
}

describe('Políticas', () => {
  it('papel que não é administrador (vindo do backend) não vê a aba nem chama a API da política', async () => {
    // O perfil guardado no navegador diz Administrador, mas o backend diz Supervisor: vale o backend.
    const chamadas = servidor('Supervisor');
    await abrir('Administrador');
    expect(await screen.findByText(/é gerenciada pelo administrador/)).toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'navegação' })).queryByText('Políticas')).toBeNull();
    expect(chamadas.some((c) => c.url.startsWith('/supervisao/politica'))).toBe(false);
  });

  it('administrador publica só o que mudou sobre a versão vista, com confirmação e destaque do que amplia', async () => {
    const chamadas = servidor('Administrador');
    await abrir('Administrador');
    expect(within(screen.getByRole('navigation', { name: 'navegação' })).getByText('Políticas')).toBeInTheDocument();
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: /processos/ }));
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    const resumo = screen.getByTestId('resumo-politica');
    expect(resumo).toHaveTextContent('amplia');
    expect(resumo).toHaveTextContent('horario, processos');
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/publicada pelo backend como v4/)).toBeInTheDocument();
    const put = chamadas.filter((c) => c.metodo === 'PUT');
    expect(put).toHaveLength(1);
    expect(put[0].corpo).toEqual({
      versaoEsperada: 3,
      conteudo: { ...VIGENTE, assuntosAutonomos: ['horario', 'processos'] },
    });
    // Depois do sucesso, relê pelo GET.
    expect(chamadas.filter((c) => c.url === '/supervisao/politica' && c.metodo === 'GET').length).toBeGreaterThanOrEqual(2);
  });

  it('409 com versaoAtual mantém o rascunho, relê a vigente e não reenvia sozinho', async () => {
    const chamadas = servidor('Administrador', { puts: [{ status: 409, corpo: { detail: 'a política mudou desde a última consulta', versaoAtual: 5 } }, { status: 200, corpo: { versao: 6, id: null, detalhe: null } }] });
    await abrir('Administrador');
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: /processos/ }));
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/A política mudou enquanto você editava \(agora v5\)/)).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Publicar como v6' })).toBeInTheDocument());
    expect(screen.getByTestId('resumo-politica')).toHaveTextContent('horario, processos');
    expect(chamadas.filter((c) => c.metodo === 'PUT')).toHaveLength(1);
    // Confirmando de novo, a mudança do outro administrador ("boletos") não é desfeita.
    await u.click(screen.getByRole('button', { name: 'Publicar como v6' }));
    await waitFor(() => expect(chamadas.filter((c) => c.metodo === 'PUT')).toHaveLength(2));
    expect(chamadas.filter((c) => c.metodo === 'PUT')[1].corpo).toEqual({
      versaoEsperada: 5,
      conteudo: { ...VIGENTE, assuntosExigemHumano: ['boletos'], assuntosAutonomos: ['horario', 'processos'] },
    });
  });

  it('sugere só assuntos de conhecimento aprovado e vigente', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    expect(await screen.findByRole('button', { name: /processos/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /sugestao-do-cliente/ })).toBeNull();
  });

  it('409 sem versaoAtual (trava do banco) e 422 aparecem como recusa do backend, sem recarregar', async () => {
    servidor('Administrador', {
      puts: [
        { status: 409, corpo: { detail: 'operação recusada pelo banco' } },
        { status: 422, corpo: { detail: 'domínio permitido genérico demais: \'<b>com</b>\'' } },
      ],
    });
    await abrir('Administrador');
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: /processos/ }));
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/conflito de estado \(409\): operação recusada pelo banco/)).toBeInTheDocument();
    expect(screen.queryByText(/A política mudou enquanto você editava/)).toBeNull();
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/regra não atendida \(422\): domínio permitido genérico demais: '<b>com<\/b>'/)).toBeInTheDocument();
    expect(document.querySelector('.painel b')).toBeNull();
  });

  it('sem política (404): o resumo avisa que a primeira versão ativa o atendimento automático', async () => {
    const chamadas = servidor('Administrador', { politica: { status: 404, corpo: null }, puts: [{ status: 200, corpo: { versao: 1, id: null, detalhe: null } }] });
    await abrir('Administrador');
    const u = userEvent.setup();
    expect(await screen.findByText(/hoje toda mensagem vai para atendimento humano/)).toBeInTheDocument();
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    expect(screen.getByTestId('resumo-politica')).toHaveTextContent('Primeira política: ativa o atendimento automático');
    await u.click(screen.getByRole('button', { name: 'Publicar como v1' }));
    await screen.findByText(/publicada pelo backend como v1/);
    expect(chamadas.find((c) => c.metodo === 'PUT')!.corpo).toEqual({ versaoEsperada: 0, conteudo: {} });
  });
});
