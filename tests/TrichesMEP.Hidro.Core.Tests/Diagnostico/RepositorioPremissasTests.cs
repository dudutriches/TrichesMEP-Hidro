using System;
using System.IO;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Diagnostico;
using TrichesMEP.Hidro.Core.Tests.Apoio;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Diagnostico
{
    public sealed class RepositorioPremissasTests : IDisposable
    {
        readonly PastaTemporaria _pasta = new PastaTemporaria();
        string Raiz => Path.Combine(_pasta.Caminho, "premissas");
        RepositorioPremissas Repositorio => new RepositorioPremissas(Raiz);
        static IdentidadeModelo Modelo(string caminho = @"C:\Obras\Projeto.rvt", string uid = "projeto-123")
            => IdentidadeModelo.Criar(caminho, uid);
        string Arquivo(IdentidadeModelo modelo) => Path.Combine(Raiz, modelo.Chave + ".json");
        static PremissasDiagnostico Dados(string material = "PVC") => new PremissasDiagnostico
        { Padrao = PadraoImovel.Medio, AguaQuente = ContextoAguaQuente.Ausente, MaterialAF = material };
        public void Dispose() => _pasta.Dispose();

        [Fact]
        public void Identidade_normaliza_caminho_mas_separa_copias_e_outro_documento_no_mesmo_caminho()
        {
            var a = Modelo(@"C:\Obras\Projeto.rvt");
            var normalizado = Modelo("c:/obras/./projeto.rvt");
            Assert.True(a.Persistente);
            Assert.Equal(a.Chave, normalizado.Chave);
            Assert.NotEqual(a.Chave, Modelo(@"C:\Copias\Projeto.rvt").Chave);
            Assert.NotEqual(a.Chave, Modelo(uid: "outro-projeto").Chave);
            Assert.Matches("^[0-9a-f]{64}$", a.Chave);
        }

        [Fact]
        public void Identidade_UNC_valida_pode_persistir()
        {
            var modelo = Modelo(@"\\servidor\obras\Projeto.rvt");
            Assert.True(modelo.Persistente);
            Assert.Equal(modelo.Chave, Modelo(@"\\SERVIDOR\OBRAS\PROJETO.RVT").Chave);
        }

        [Theory]
        [InlineData(null, "uid")]
        [InlineData("", "uid")]
        [InlineData("Projeto.rvt", "uid")]
        [InlineData(@"C:Projeto.rvt", "uid")]
        [InlineData(@"\Obras\Projeto.rvt", "uid")]
        [InlineData("https://servidor/Projeto.rvt", "uid")]
        [InlineData(@"C:\Obras\*.rvt", "uid")]
        [InlineData(@"C:\Obras\Projeto.rvt", null)]
        [InlineData(@"C:\Obras\Projeto.rvt", " ")]
        public void Identidade_incompleta_ou_ambigua_e_temporaria(string caminho, string uid)
        {
            var modelo = IdentidadeModelo.Criar(caminho, uid);
            Assert.False(modelo.Persistente);
            Assert.Null(modelo.Chave);
            Assert.False(string.IsNullOrWhiteSpace(modelo.Motivo));
        }

        [Fact]
        public void Documento_destacado_nunca_reutiliza_identidade_de_arquivo()
        {
            var modelo = IdentidadeModelo.Criar(@"C:\Obras\Projeto.rvt", "uid", destacado: true);
            Assert.False(modelo.Persistente);
            Assert.Null(modelo.Chave);
        }

        [Fact]
        public void Ler_arquivo_ausente_nao_cria_pastas_e_retorna_desconhecido()
        {
            var leitura = Repositorio.Ler(Modelo());
            Assert.True(leitura.PodeSalvar);
            Assert.False(leitura.Carregada);
            Assert.Null(leitura.Aviso);
            Assert.Equal(PadraoImovel.NaoInformado, leitura.Premissas.Padrao);
            Assert.Equal(ContextoAguaQuente.NaoInformado, leitura.Premissas.AguaQuente);
            Assert.False(Directory.Exists(Raiz));
        }

        [Fact]
        public void Modelo_temporario_nao_le_nem_grava_dados_persistidos()
        {
            var modelo = IdentidadeModelo.Criar("", "uid");
            var leitura = Repositorio.Ler(modelo);
            Assert.False(leitura.PodeSalvar);
            Assert.False(leitura.Carregada);
            Assert.False(string.IsNullOrWhiteSpace(leitura.Aviso));
            Assert.Throws<InvalidOperationException>(() => Repositorio.Salvar(modelo, Dados()));
            Assert.False(Directory.Exists(Raiz));
        }

        [Fact]
        public void Salvar_reler_preserva_premissas_e_nao_compartilha_com_outra_copia()
        {
            var modelo = Modelo();
            var dados = new PremissasDiagnostico { Padrao = PadraoImovel.Alto,
                AguaQuente = ContextoAguaQuente.Central, MaterialAF = "PVC", MaterialAQ = "CPVC", Recirculacao = false };
            Repositorio.Salvar(modelo, dados);
            var leitura = Repositorio.Ler(Modelo("c:/obras/projeto.rvt"));
            Assert.True(leitura.PodeSalvar);
            Assert.True(leitura.Carregada);
            Assert.Null(leitura.Aviso);
            Assert.Equal(PadraoImovel.Alto, leitura.Premissas.Padrao);
            Assert.Equal(ContextoAguaQuente.Central, leitura.Premissas.AguaQuente);
            Assert.Equal("PVC", leitura.Premissas.MaterialAF);
            Assert.Equal("CPVC", leitura.Premissas.MaterialAQ);
            Assert.Equal(false, leitura.Premissas.Recirculacao);
            Assert.Equal(PadraoImovel.NaoInformado, Repositorio.Ler(Modelo(@"C:\Copias\Projeto.rvt")).Premissas.Padrao);
        }

        [Theory]
        [InlineData(PadraoImovel.NaoInformado, ContextoAguaQuente.NaoInformado, 0)]
        [InlineData(PadraoImovel.Economico, ContextoAguaQuente.Ausente, 1)]
        [InlineData(PadraoImovel.Medio, ContextoAguaQuente.Individual, 2)]
        [InlineData(PadraoImovel.Alto, ContextoAguaQuente.Central, 3)]
        public void Ficha_grava_padrao_e_agua_quente_pelo_numero_fixo_de_cada_membro(PadraoImovel padrao, ContextoAguaQuente aguaQuente, int numero)
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, new PremissasDiagnostico { Padrao = padrao, AguaQuente = aguaQuente });
            var premissas = JObject.Parse(File.ReadAllText(Arquivo(modelo)))["premissas"];
            Assert.Equal(JTokenType.Integer, premissas["Padrao"].Type);
            Assert.Equal(numero, (int)premissas["Padrao"]);
            Assert.Equal(JTokenType.Integer, premissas["AguaQuente"].Type);
            Assert.Equal(numero, (int)premissas["AguaQuente"]);
        }

        [Fact]
        public void Segunda_gravacao_mantem_backup_anterior()
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, Dados("PVC"));
            string original = File.ReadAllText(Arquivo(modelo));
            Repositorio.Salvar(modelo, Dados("PPR"));
            Assert.Equal(original, File.ReadAllText(Arquivo(modelo) + ".bak"));
            Assert.Equal("PPR", Repositorio.Ler(modelo).Premissas.MaterialAF);
            Assert.False(File.Exists(Arquivo(modelo) + ".tmp"));
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("{\"versao\":2}")]
        public void Arquivo_invalido_nao_e_renomeado_nem_sobrescrito(string texto)
        {
            var modelo = Modelo();
            Directory.CreateDirectory(Raiz);
            File.WriteAllText(Arquivo(modelo), texto);
            var leitura = Repositorio.Ler(modelo);
            Assert.False(leitura.PodeSalvar);
            Assert.False(leitura.Carregada);
            Assert.False(string.IsNullOrWhiteSpace(leitura.Aviso));
            Assert.Throws<InvalidOperationException>(() => Repositorio.Salvar(modelo, Dados()));
            Assert.Equal(texto, File.ReadAllText(Arquivo(modelo)));
            Assert.Single(Directory.GetFiles(Raiz));
        }

        [Theory]
        [InlineData("versao")]
        [InlineData("caminho")]
        [InlineData("uniqueId")]
        [InlineData("chave")]
        public void Envelope_incompativel_revalida_no_salvar_e_preserva_original(string campo)
        {
            var modelo = Modelo();
            Assert.True(Repositorio.Ler(modelo).PodeSalvar);
            Repositorio.Salvar(modelo, Dados());
            var json = JObject.Parse(File.ReadAllText(Arquivo(modelo)));
            if (campo == "versao") json[campo] = 2;
            else json["identidade"][campo] = "outro";
            File.WriteAllText(Arquivo(modelo), json.ToString());
            string alterado = File.ReadAllText(Arquivo(modelo));
            Assert.False(Repositorio.Ler(modelo).PodeSalvar);
            Assert.Throws<InvalidOperationException>(() => Repositorio.Salvar(modelo, Dados("PPR")));
            Assert.Equal(alterado, File.ReadAllText(Arquivo(modelo)));
        }

        [Fact]
        public void Premissas_invalidas_no_disco_bloqueiam_preservando_bytes()
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, Dados());
            var json = JObject.Parse(File.ReadAllText(Arquivo(modelo)));
            json["premissas"]["Padrao"] = 999;
            File.WriteAllText(Arquivo(modelo), json.ToString());
            string original = File.ReadAllText(Arquivo(modelo));
            Assert.False(Repositorio.Ler(modelo).PodeSalvar);
            Assert.Throws<InvalidOperationException>(() => Repositorio.Salvar(modelo, Dados()));
            Assert.Equal(original, File.ReadAllText(Arquivo(modelo)));
        }

        [Theory]
        [InlineData("Padrao", "\"Medio\"")]
        [InlineData("AguaQuente", "true")]
        [InlineData("MaterialAF", "12")]
        [InlineData("MaterialAQ", "{}")]
        [InlineData("Recirculacao", "\"false\"")]
        public void Tipo_de_campo_invalido_nao_e_convertido_silenciosamente(string campo, string valor)
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, Dados());
            var json = JObject.Parse(File.ReadAllText(Arquivo(modelo)));
            json["premissas"][campo] = JToken.Parse(valor);
            File.WriteAllText(Arquivo(modelo), json.ToString());
            string original = File.ReadAllText(Arquivo(modelo));
            Assert.False(Repositorio.Ler(modelo).Carregada);
            Assert.Throws<InvalidOperationException>(() => Repositorio.Salvar(modelo, Dados()));
            Assert.Equal(original, File.ReadAllText(Arquivo(modelo)));
        }

        [Fact]
        public void Campo_ausente_nao_vira_premissa_desconhecida_silenciosamente()
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, Dados());
            var json = JObject.Parse(File.ReadAllText(Arquivo(modelo)));
            ((JObject)json["premissas"]).Property("MaterialAF").Remove();
            File.WriteAllText(Arquivo(modelo), json.ToString());
            Assert.False(Repositorio.Ler(modelo).Carregada);
            Assert.False(Repositorio.Ler(modelo).PodeSalvar);
        }

        [Fact]
        public void Dados_invalidos_nao_criam_arquivo()
        {
            var dados = Dados(new string('x', 121));
            Assert.Throws<ArgumentException>(() => Repositorio.Salvar(Modelo(), dados));
            Assert.False(Directory.Exists(Raiz));
        }

        [Fact]
        public void Arquivo_bloqueado_impede_salvar_sem_perder_original()
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, Dados());
            string original = File.ReadAllText(Arquivo(modelo));
            using (new FileStream(Arquivo(modelo), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var erro = Record.Exception(() => Repositorio.Salvar(modelo, Dados("PPR")));
                Assert.True(erro is IOException || erro is UnauthorizedAccessException, erro?.ToString());
            }
            Assert.Equal(original, File.ReadAllText(Arquivo(modelo)));
            Assert.False(File.Exists(Arquivo(modelo) + ".tmp"));
        }

        [Fact]
        public void Arquivo_somente_leitura_bloqueia_sem_alteracao()
        {
            var modelo = Modelo();
            Repositorio.Salvar(modelo, Dados());
            string original = File.ReadAllText(Arquivo(modelo));
            File.SetAttributes(Arquivo(modelo), FileAttributes.ReadOnly);
            var leitura = Repositorio.Ler(modelo);
            Assert.False(leitura.PodeSalvar);
            Assert.True(leitura.Carregada);
            Assert.Equal("PVC", leitura.Premissas.MaterialAF);
            Assert.Throws<InvalidOperationException>(() => Repositorio.Salvar(modelo, Dados("PPR")));
            Assert.Equal(original, File.ReadAllText(Arquivo(modelo)));
        }
    }
}
