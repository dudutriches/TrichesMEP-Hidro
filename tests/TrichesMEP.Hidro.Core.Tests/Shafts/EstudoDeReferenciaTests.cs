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

    /// <summary>Os testes que medem tempo, e os que tomam todos os núcleos, rodam sem outras classes em paralelo: num executor
    /// ocupado, o relógio passaria do limite sem defeito no código.</summary>
    [CollectionDefinition(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho, DisableParallelization = true)]
    public sealed class ColecaoAnaliseDeShafts
    {
    }

    /// <summary>Compara a análise com os arranjos de um estudo feito à mão. O esquema dos arquivos está no LEIA-ME da pasta.</summary>
    [Collection(ForaDoTesteDeDesempenho)]
    public sealed class EstudoDeReferenciaTests
    {
        /// <summary>Coleção que este teste divide com os que medem tempo: as análises em paralelo daqui tomam todos os
        /// núcleos e não podem rodar junto com a medição.</summary>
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
        public void MantidosSaoViaveisEReprovadosNaoPassam() => ConferirArranjos(null, ComoNoEstudo);

        [FatoComEstudoDeReferencia]
        public void ForroAltoDemaisNoPavimentoTodoDaListaEmVezDeRecusa() => ConferirArranjos(2600, ComRebaixoNoFimDaLista);

        /// <param name="peDireitoMm">No pavimento analisado inteiro, no lugar do que está no arquivo. Nulo não muda nada.</param>
        private void ConferirArranjos(double? peDireitoMm,
            Func<(string Nome, bool Mantido, PedidoDeAnalise Pedido), (string Linha, bool Passou)> conferir)
        {
            // Cada arranjo é uma análise própria; em paralelo, para o teste não alongar a suíte.
            var conferidos = Arquivos().OrderBy(a => a, StringComparer.Ordinal).SelectMany(arquivo =>
            {
                JObject estudo = JObject.Parse(File.ReadAllText(arquivo));
                if (peDireitoMm != null)
                {
                    estudo["analisado"]["peDireitoMm"] = peDireitoMm;
                    estudo["analisado"]["emTodoOPavimento"] = true;
                }
                return Arranjos(arquivo, estudo);
            }).ToList().AsParallel().AsOrdered().Select(conferir).ToList();

            foreach (var (linha, _) in conferidos) _saida.WriteLine(linha);
            Assert.Empty(conferidos.Where(c => !c.Passou).Select(c => c.Linha));
        }

        private static (string Linha, bool Passou) ComRebaixoNoFimDaLista((string Nome, bool Mantido, PedidoDeAnalise Pedido) arranjo)
        {
            List<bool> pedeRebaixo = AnaliseDeShafts.Executar(arranjo.Pedido, null, CancellationToken.None).Locais
                .Where(l => l.Viavel).Select(l => l.SobraMm < 0).ToList();
            return ($"{arranjo.Nome}: {pedeRebaixo.Count} viável(is), {pedeRebaixo.Count(p => p)} com o forro mais baixo",
                pedeRebaixo.Contains(true) && pedeRebaixo.OrderBy(p => p).SequenceEqual(pedeRebaixo));
        }

        private static (string Linha, bool Passou) ComoNoEstudo((string Nome, bool Mantido, PedidoDeAnalise Pedido) arranjo)
        {
            PedidoDeAnalise pedido = arranjo.Pedido;
            ResultadoDaAnalise resultado = AnaliseDeShafts.Executar(pedido, null, CancellationToken.None);
            LocalAnalisado local = resultado.Locais.Single(l => l.Local.DoUsuario);
            string medidas = local.Viavel
                ? FormattableString.Invariant($"{local.ComprimentoMm / 1000:0.00} m, sobra {local.SobraMm:0} mm, ") +
                    $"{local.Vigas.Count} viga(s), {local.Travessias.Count} travessia(s)"
                : $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}";
            string linha = $"{arranjo.Nome} ({(arranjo.Mantido ? "mantido" : "reprovado")}): {medidas}; " +
                $"{resultado.Locais.Count - 1} local(is) achado(s), {resultado.Descartados.Count} descartado(s)";
            // O mantido passa com o forro de hoje. Quem pede rebaixo também é viável, mas com a sobra negativa.
            if (arranjo.Mantido) return (linha, local.SobraMm >= 0);

            // Um motivo geométrico vem antes da rota e esconderia a queda: o trecho 2 é conferido à parte. Só "sem queda"
            // reprova: sem destino no arranjo, ou sem partida nele, a busca responde "sem rota", e o arranjo passaria em falso.
            List<PrumadaDeEntrada> comRota = pedido.Prumadas.Where(p => p.TemRota).ToList();
            var grade = new GradeDeRotas(pedido.Abaixo, new AlturasDoPavimento(pedido.Abaixo, pedido.AlturasDoAbaixo), pedido.AreasSemTubo,
                comRota.Select(p => p.Ponto).ToList(), comRota.Max(p => p.DiametroExternoDoDesvioMm), pedido.DescidaDaCurvaMm);
            SituacaoDaBusca trecho2 = BuscaDeRotas.DoDestino(grade, pedido.Destinos, comRota.Max(p => p.DeclividadePercentual),
                CancellationToken.None).Ate(local.Local.Retangulo).Situacao;
            return ($"{linha}; trecho 2 à parte: {trecho2}", !local.Viavel && trecho2 == SituacaoDaBusca.SemQueda);
        }

        private static IEnumerable<(string Nome, bool Mantido, PedidoDeAnalise Pedido)> Arranjos(string arquivo, JObject estudo)
        {
            PavimentoLido analisado = Pavimento(estudo["analisado"]), abaixo = Pavimento(estudo["abaixo"]);
            RegiaoEmPlanta[] semTubo = estudo["semShaftESemTubo"].Select(Regiao).ToArray();
            foreach (JToken arranjo in estudo["arranjos"])
            {
                PrumadaDeEntrada[] prumadas = arranjo["prumadas"].Select(p => new PrumadaDeEntrada((string)p["nome"],
                    Ler<RedeDaPrumada>(p["rede"]), Em(p["ponto"]), (double)p["dnMm"], (double?)p["externoMm"],
                    (double)estudo["declividadePercentual"])).ToArray();
                JToken dimensoes = arranjo["dimensoes"], destino = arranjo["destino"];
                var pedido = new PedidoDeAnalise(analisado: analisado, abaixo: abaixo,
                    alturasDoAnalisado: Alturas(estudo["analisado"]), alturasDoAbaixo: Alturas(estudo["abaixo"]), prumadas: prumadas,
                    dimensoes: dimensoes == null
                        ? DimensoesDoShaft.Sugerir(prumadas) : new DimensoesDoShaft((double)dimensoes[0], (double)dimensoes[1]),
                    descidaDaCurvaMm: AnaliseDeShafts.DescidaPadraoMm, areasSemShaft: new RegiaoEmPlanta[0], areasSemTubo: semTubo,
                    destinos: destino == null ? new RegiaoEmPlanta[0] : new[] { Regiao(estudo["destinos"][(string)destino]) },
                    existentes: new ShaftExistente[0], pontosDoUsuario: new[] { Em(arranjo["ponto"]) },
                    pendenciasDaLeitura: new string[0]);
                yield return ($"{Path.GetFileNameWithoutExtension(arquivo)} / {(string)arranjo["nome"]}",
                    (string)arranjo["situacao"] == "mantido", pedido);
            }
        }

        private static PavimentoLido Pavimento(JToken pavimento) => new PavimentoLido((double)pavimento["nivelMm"],
            (double)pavimento["nivelAcimaMm"], pavimento["elementos"].Select(e => new Prisma((string)e["referencia"],
                Ler<CategoriaDoPrisma>(e["categoria"]), new RegiaoEmPlanta(Contorno(e["contorno"]), e["furos"]?.Select(Contorno).ToList()),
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
        private static T Ler<T>(JToken nome) where T : struct => (T)Enum.Parse(typeof(T), (string)nome);
    }
}
