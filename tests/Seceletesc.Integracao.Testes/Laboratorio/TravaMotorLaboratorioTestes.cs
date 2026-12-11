using Microsoft.Extensions.Configuration;
using Seceletesc.Laboratorio;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Motor do laboratório (critério A7; decisão 67): só o simulado ou o Ollama local em loopback literal, com modelo
/// aprovado, e a escolha vem só do arquivo do laboratório (nenhuma variável de ambiente troca motor ou endereço).
/// </summary>
public sealed class TravaMotorLaboratorioTestes
{
    private static Dictionary<string, string?> Ollama(string endereco = "http://127.0.0.1:11434", string modelo = "qwen3:8b") => new()
    {
        ["Motor:Provedor"] = "ollama",
        ["Motor:Ollama:Endereco"] = endereco,
        ["Motor:Ollama:Modelo"] = modelo,
    };

    private static List<string> Conferir(Dictionary<string, string?> arquivo, Dictionary<string, string?>? sobreposicao = null)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(arquivo).AddInMemoryCollection(sobreposicao ?? []).Build();
        return TravasLaboratorio.ConferirMotor(cfg, arquivo);
    }

    [Fact]
    public void Simulado_e_Ollama_em_loopback_passam()
    {
        Assert.Empty(Conferir(new() { ["Motor:Provedor"] = "laboratorio" }));
        Assert.Empty(Conferir(Ollama()));
        Assert.Empty(Conferir(Ollama("http://[::1]:11434", "deepseek-r1:8b")));
    }

    [Theory]
    [InlineData("indisponivel")]
    [InlineData("openai")]
    [InlineData("")]
    public void Outro_provedor_recusa(string provedor) =>
        Assert.Contains("Motor:Provedor diferente de laboratorio ou ollama", Conferir(new() { ["Motor:Provedor"] = provedor }));

    [Theory]
    [InlineData("http://localhost:11434", "qwen3:8b")]
    [InlineData("http://10.0.0.5:11434", "qwen3:8b")]
    [InlineData("http://127.0.0.1:11434", "llama3:70b")]
    public void Endereco_ou_modelo_fora_da_regra_recusa(string endereco, string modelo) =>
        Assert.NotEmpty(Conferir(Ollama(endereco, modelo)));

    [Theory]
    [InlineData("Motor:Provedor", "ollama")]
    [InlineData("Motor:Ollama:Endereco", "http://127.0.0.1:9999")]
    [InlineData("Motor:Ollama:Modelo", "deepseek-r1:8b")]
    public void Valor_vindo_de_fora_do_arquivo_recusa(string campo, string valor)
    {
        var arquivo = campo == "Motor:Provedor" ? new Dictionary<string, string?> { ["Motor:Provedor"] = "laboratorio" } : Ollama();
        Assert.Contains($"{campo} vindo de fora da configuração do laboratório", Conferir(arquivo, new() { [campo] = valor }));
    }
}
