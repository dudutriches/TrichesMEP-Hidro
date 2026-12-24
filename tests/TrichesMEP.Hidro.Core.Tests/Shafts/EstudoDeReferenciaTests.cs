using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using Xunit.Abstractions;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Pulado quando a pasta local do estudo de referência, que fica fora do git, não tem nenhum arquivo.</summary>
    public sealed class FatoComEstudoDeReferenciaAttribute : FactAttribute
    {
        public FatoComEstudoDeReferenciaAttribute()
        {
            if (EstudoDeReferenciaTests.Arquivos().Length == 0) Skip = "Sem referencia*.json em .local/shafts.";
        }
    }

    /// <summary>Compara a análise com os arranjos de um estudo feito à mão. O esquema dos arquivos está no LEIA-ME da pasta.</summary>
    [Collection(ForaDoTesteDeDesempenho)]
    public sealed class EstudoDeReferenciaTests
    {
        /// <summary>Coleção que este teste divide com o de desempenho da análise: as análises em paralelo daqui tomam todos
        /// os núcleos e não podem rodar junto com a medição.</summary>
        internal const string ForaDoTesteDeDesempenho = "Análise de shafts";

        private readonly ITestOutputHelper _saida;

        public EstudoDeReferenciaTests(ITestOutputHelper saida) { _saida = saida; }

        internal static string[] Arquivos()
        {
            var pasta = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (pasta != null && !File.Exists(Path.Combine(pasta.FullName, "TrichesMEP.Hidro.sln"))) pasta = pasta.Parent;
            string doEstudo = pasta == null ? null : Path.Combine(pasta.FullName, ".local", "shafts");
            return doEstudo != null && Directory.Exists(doEstudo) ? Directory.GetFiles(doEstudo, "referencia*.json") : new string[0];
        }

        [FatoComEstudoDeReferencia]
        public void MantidosSaoViaveisEReprovadosNaoPassam()
        {
            // Cada arranjo é uma análise própria; em paralelo, para o teste não alongar a suíte.
            var conferidos = Arquivos().OrderBy(a => a, StringComparer.Ordinal)
                .SelectMany(arquivo => Arranjos(arquivo, JObject.Parse(File.ReadAllText(arquivo)))).ToList()
                .AsParallel().AsOrdered().Select(Conferir).ToList();

            foreach (var (linha, _) in conferidos) _saida.WriteLine(linha);
            Assert.Empty(conferidos.Where(c => !c.Passou).Select(c => c.Linha));
        }

        private static (string Linha, bool Passou) Conferir((string Nome, bool Mantido, PedidoDeAnalise Pedido) arranjo)
        {
            PedidoDeAnalise pedido = arranjo.Pedido;
            ResultadoDaAnalise resultado = AnaliseDeShafts.Executar(pedido, null, CancellationToken.None);
            LocalAnalisado local = resultado.Locais.Single(l => l.Local.DoUsuario);
            bool viavel = local.Verificacao.Motivo == MotivoDeDescarte.Nenhum;
            string medidas = viavel
                ? FormattableString.Invariant($"{local.ComprimentoMm / 1000:0.00} m, sobra {local.SobraMm:0} mm, ") +
                    $"{local.Vigas.Count} viga(s), {local.Travessias.Count} travessia(s)"
                : $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}";
            string linha = $"{arranjo.Nome} ({(arranjo.Mantido ? "mantido" : "reprovado")}): {medidas}; " +
                $"{resultado.Locais.Count - 1} local(is) achado(s), {resultado.Descartados.Count} descartado(s)";
            if (arranjo.Mantido) return (linha, viavel);

            // Um motivo geométrico vem antes da rota e esconderia a queda: o trecho 2 é conferido à parte.
            List<PrumadaDeEntrada> comRota = pedido.Prumadas.Where(p => p.TemRota).ToList();
            var grade = new GradeDeRotas(pedido.Abaixo, new AlturasDoPavimento(pedido.Abaixo, pedido.AlturasDoAbaixo), pedido.AreasSemTubo,
                comRota.Select(p => p.Ponto).ToList(), comRota.Max(p => p.DiametroExternoDoDesvioMm), pedido.DescidaDaCurvaMm);
            SituacaoDaBusca trecho2 = BuscaDeRotas.DoDestino(grade, pedido.Destinos, comRota.Max(p => p.DeclividadePercentual),
                CancellationToken.None).Ate(local.Local.Retangulo).Situacao;
            return ($"{linha}; trecho 2 à parte: {trecho2}", !viavel && trecho2 != SituacaoDaBusca.ComRota);
        }

        private static IEnumerable<(string Nome, bool Mantido, PedidoDeAnalise Pedido)> Arranjos(string arquivo, JObject estudo)
        {
            PavimentoLido analisado = Pavimento(estudo["analisado"]), abaixo = Pavimento(estudo["abaixo"]);
            RegiaoEmPlanta[] semTubo = estudo["semShaftESemTubo"].Select(Regiao).ToArray();
            foreach (JToken arranjo in estudo["arranjos"])
            {
                PrumadaDeEntrada[] prumadas = arranjo["prumadas"].Select(p => new PrumadaDeEntrada((string)p["nome"],
                    Enum<RedeDaPrumada>(p["rede"]), Em(p["ponto"]), (double)p["dnMm"], (double?)p["externoMm"],
                    (double)estudo["declividadePercentual"])).ToArray();
                JToken dimensoes = arranjo["dimensoes"], destino = arranjo["destino"];
                var pedido = new PedidoDeAnalise(analisado, abaixo, Alturas(estudo["analisado"]), Alturas(estudo["abaixo"]), prumadas,
                    dimensoes == null ? DimensoesDoShaft.Sugerir(prumadas) : new DimensoesDoShaft((double)dimensoes[0], (double)dimensoes[1]),
                    AnaliseDeShafts.DescidaPadraoMm, new RegiaoEmPlanta[0], semTubo,
                    destino == null ? new RegiaoEmPlanta[0] : new[] { Regiao(estudo["destinos"][(string)destino]) },
                    new ShaftExistente[0], new[] { Em(arranjo["ponto"]) }, new string[0]);
                yield return ($"{Path.GetFileNameWithoutExtension(arquivo)} / {(string)arranjo["nome"]}",
                    (string)arranjo["situacao"] == "mantido", pedido);
            }
        }

        private static PavimentoLido Pavimento(JToken pavimento) => new PavimentoLido((double)pavimento["nivelMm"],
            (double)pavimento["nivelAcimaMm"], pavimento["elementos"].Select(e => new Prisma((string)e["referencia"],
                Enum<CategoriaDoPrisma>(e["categoria"]), new RegiaoEmPlanta(Contorno(e["contorno"]), e["furos"]?.Select(Contorno).ToList()),
                (double)e["fundoMm"], (double)e["topoMm"])).ToList());

        private static AlturasInformadas Alturas(JToken pavimento)
        {
            bool emTodoOPavimento = (bool?)pavimento["emTodoOPavimento"] ?? false;
            return new AlturasInformadas((double?)pavimento["peDireitoMm"], (double?)pavimento["alturaAteALajeMm"],
                peDireitoEmTodoOPavimento: emTodoOPavimento, lajeEmTodoOPavimento: emTodoOPavimento);
        }

        private static RegiaoEmPlanta Regiao(JToken contorno) => new RegiaoEmPlanta(Contorno(contorno));
        private static IReadOnlyList<Ponto> Contorno(JToken contorno) => contorno.Select(Em).ToList();
        private static Ponto Em(JToken ponto) => new Ponto((double)ponto[0], (double)ponto[1], 0);
        private static T Enum<T>(JToken nome) where T : struct => (T)System.Enum.Parse(typeof(T), (string)nome);
    }
}
