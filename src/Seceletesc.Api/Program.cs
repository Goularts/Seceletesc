using Seceletesc.Api;
using Seceletesc.Api.Supervisao;

if (args.Length > 0 && ComandosAdministracao.EhComando(args[0]))
{
    return await ComandosAdministracao.ExecutarAsync(args).ConfigureAwait(false);
}

var builder = WebApplication.CreateBuilder(args);

// O laboratório (F5) tem host próprio (src/Seceletesc.Laboratorio) com travas de isolamento; a API comum não sobe nele
// nem com motor simulado (decisão 55).
if (builder.Environment.IsEnvironment(ComposicaoApi.AmbienteLaboratorio))
{
    throw new InvalidOperationException("O ambiente Laboratorio só roda no host src/Seceletesc.Laboratorio.");
}

if (ComposicaoApi.ProvedorMotor(builder.Configuration) != ComposicaoApi.MotorIndisponivel)
{
    throw new InvalidOperationException("Motor:Provedor desconhecido nesta API: nenhum provedor de IA foi aprovado (use 'indisponivel').");
}

ComposicaoApi.AdicionarServicos(builder);
var app = builder.Build();

if (await ComposicaoApi.BancoEhDoLaboratorioAsync(app.Configuration).ConfigureAwait(false))
{
    throw new InvalidOperationException("O banco configurado é do laboratório: a API comum não o usa (decisão 55).");
}

ComposicaoApi.Mapear(app);

await app.RunAsync().ConfigureAwait(false);
return 0;

/// <summary>Ponto de entrada visível para os testes (WebApplicationFactory).</summary>
public partial class Program;
