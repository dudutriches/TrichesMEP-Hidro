using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal static class TransicaoCompartilhada
    {
        internal static ResultadoDaAnalise Executar(PedidoDeAnalise pedido, IReadOnlyList<LocalAnalisado> origens,
            IReadOnlyList<TuboDaDescida> tubos, int indice, IProgress<double> progresso, CancellationToken cancelar,
            LocalDeShaft planejado)
        {
            cancelar.ThrowIfCancellationRequested();
            var primeira = origens[0].Descida;
            var parada = primeira.Caminho.Pavimentos[indice];
            if (pedido.Descida == null || pedido.Destinos.Count > 0 ||
                Math.Abs(pedido.Analisado.NivelMm - parada.Pavimento.NivelMm) > Medida.Epsilon ||
                tubos.Count != pedido.Prumadas.Count || !tubos.Zip(pedido.Prumadas, MesmoTubo).All(t => t))
                throw new InvalidOperationException("As prumadas ou o nível da transição mudaram. Refaça a escolha no pavimento tipo.");

            var etapas = new Etapas(progresso, origens.Count + 1);
            var conjunto = AnaliseDeShafts.Executar(pedido, etapas, cancelar, Eixos(origens), planejado: planejado);
            var individuais = new List<ResultadoDaAnalise>();
            int inicio = 0;
            foreach (var origem in origens)
            {
                cancelar.ThrowIfCancellationRequested();
                int quantos = TubosDaTransicao.NoAndar(origem.Descida, indice).Count();
                var prumadas = pedido.Prumadas.Skip(inicio).Take(quantos).ToList();
                inicio += quantos;
                var isolado = new PedidoDeAnalise(pedido.Analisado, pedido.Abaixo, pedido.AlturasDoAnalisado,
                    pedido.AlturasDoAbaixo, prumadas, DimensoesDoShaft.Sugerir(prumadas), pedido.DescidaDaCurvaMm,
                    pedido.AreasSemShaft, pedido.AreasSemTubo, pedido.Destinos, pedido.Existentes, pedido.PontosDoUsuario,
                    pedido.PendenciasDaLeitura, pedido.AvisosDaLeitura, pedido.Descida);
                etapas.Proxima();
                individuais.Add(AnaliseDeShafts.Executar(isolado, etapas, cancelar));
            }
            cancelar.ThrowIfCancellationRequested();
            var nomes = TextoDaDescida.Lista(origens.SelectMany(o => o.Lugar.Aparelhos).Select(a => a.Nome));
            var primeiras = individuais.Select(PrimeiraOpcao).ToList();
            conjunto.Comparacao = Comparar(nomes, conjunto, primeiras);
            if (origens.Count <= 3 && !primeiras.Contains(null) && Sobrepoem(primeiras))
                conjunto.Comparacao += Separadas(origens, individuais, cancelar);
            return conjunto;
        }

        internal static IReadOnlyList<Ponto> Eixos(IReadOnlyList<LocalAnalisado> origens)
        {
            var centros = origens.Select(o => o.Local.Centro).ToList();
            var eixos = centros.SelectMany((p, i) => centros.Take(i).Select(q => Aparelho.Media(new[] { p, q }))).ToList();
            if (centros.Count > 2) eixos.Add(Aparelho.Media(centros));
            return eixos;
        }

        internal static bool MesmoTubo(TuboDaDescida t, PrumadaDeEntrada p) => t.Rede == p.Rede &&
            Math.Abs(t.DnMm - p.DnMm) <= Medida.Epsilon && Medida.Horizontal(t.Centro, p.Ponto) <= Medida.Epsilon &&
            Math.Abs(t.ExternoMm - p.DiametroExternoDoDesvioMm) <= Medida.Epsilon;

        private static bool Candidata(LocalAnalisado l) => l.Viavel && l.Descida?.Vencidos > 0 &&
            l.Descida.Situacao != SituacaoDaDescida.NaoConferida && l.Verificacao.JaInserido == null;

        private static LocalAnalisado PrimeiraOpcao(ResultadoDaAnalise resultado) => resultado.Locais.FirstOrDefault(Candidata);

        private static bool Direta(LocalAnalisado l) => l.Descida.ChegaAoFim && l.Descida.DeFora.Count == 0;

        private static double Rebaixo(LocalAnalisado l) => Math.Max(0, -TextoDeShafts.SobraInteiraMm(l).Value);

        private static string Medidas(params LocalAnalisado[] locais)
        {
            double rebaixo = locais.Max(Rebaixo);
            string forro = rebaixo > 0 ? $"rebaixo de {Numero(rebaixo)} mm" : "forro atual";
            return $"{Numero(locais.Sum(l => l.ComprimentoMm.Value) / 1000, "0.00")} m, {forro}";
        }

        private static string Comparar(string nomes, ResultadoDaAnalise resultado, List<LocalAnalisado> separados)
        {
            var comum = PrimeiraOpcao(resultado);
            string junto = comum == null ? "Sem posição comum com descida conferida."
                : $"Um shaft em {TextoDeShafts.DoLocal(comum.Local)} · {Medidas(comum)}. " +
                    (Direta(comum) ? "Chega à saída." : "Confira a continuação e os tubos.");
            string texto = $"{nomes}. {junto}";
            if (comum != null && comum.SobraMm >= 0 && comum.SobraMm < LocalEmAnalise.SobraQueAvisaMm)
                texto += comum.SobraMm < 0.1 ? " Sobra de queda inferior a 0,1 mm."
                    : $" Sobra de queda de apenas {Numero(Math.Floor(comum.SobraMm.Value * 10) / 10, "0.#")} mm.";
            if (comum != null) texto += Alternativa(comum, resultado.Locais);
            if (separados.Contains(null)) return texto + " Faltou posição individual para comparar.";
            string conflito = Sobrepoem(separados) ? " As reservas individuais se sobrepõem." : "";
            string custo = "";
            if (comum != null)
            {
                double aMais = Rebaixo(comum) - separados.Max(Rebaixo);
                double percurso = comum.ComprimentoMm.Value - separados.Sum(l => l.ComprimentoMm.Value);
                if (aMais > 0) custo += $" O shaft comum exige mais {Numero(aMais)} mm de rebaixo.";
                if (percurso >= 10) custo += $" O percurso conjunto aumenta {Numero(percurso / 1000, "0.00")} m.";
            }
            return texto + $"\nEm separado, {separados.Count} shafts · {Medidas(separados.ToArray())}. " +
                $"Até a saída em linha reta, {separados.Count(Direta)} de {separados.Count}.{conflito}{custo}";
        }

        private static bool Sobrepoem(IReadOnlyList<LocalAnalisado> locais) =>
            locais.Where((a, i) => locais.Take(i).Any(b => a.Local.Sobrepoe(b.Local.Retangulo))).Any();

        // Até 20² pares ou 20³ trios. Descarta o par incompatível antes de procurar a terceira reserva.
        private static string Separadas(IReadOnlyList<LocalAnalisado> origens, List<ResultadoDaAnalise> individuais,
            CancellationToken cancelar)
        {
            bool Compativeis(LocalAnalisado[] anteriores, LocalAnalisado proxima)
            {
                cancelar.ThrowIfCancellationRequested();
                if (anteriores.Any(l => proxima.Local.Sobrepoe(l.Local.Retangulo))) return false;
                var rotas = anteriores.Append(proxima).SelectMany(l => l.Trecho1).ToList();
                return !MesmaChegada(rotas) && MaiorTrechoComumMm(rotas) == 0 &&
                    !anteriores.Any(l => l.Simulacao != null && proxima.Simulacao != null && proxima.Simulacao.InterfereCom(l.Simulacao));
            }
            IEnumerable<LocalAnalisado[]> grupos = new[] { Array.Empty<LocalAnalisado>() };
            foreach (var resultado in individuais)
            {
                var opcoes = resultado.Locais.Where(l => Candidata(l) && Direta(l)).Take(AnaliseDeShafts.LocaisNaLista).ToList();
                grupos = grupos.SelectMany(g => opcoes.Where(o => Compativeis(g, o)).Select(o => g.Append(o).ToArray()));
            }
            var melhores = grupos.OrderBy(g => g.Max(Rebaixo)).ThenBy(g => g.Sum(l => l.ComprimentoMm.Value)).FirstOrDefault();
            if (melhores == null) return "\nSem combinação separada até a saída livre dessas coincidências entre as opções avaliadas.";
            var apoios = melhores.Select((l, i) => TextoDaDescida.Lista(origens[i].Lugar.Aparelhos.Select(a => a.Nome)) +
                " em " + TextoDeShafts.DoLocal(l));
            return $"\nSeparados sem sobreposição de reservas, trecho comum, cruzamento ou chegada igual · {Medidas(melhores)}. " +
                string.Join(". ", apoios) + ". Confira cada posição e seus avisos antes de inserir.";
        }

        private static string Alternativa(LocalAnalisado comum, IReadOnlyList<LocalAnalisado> locais)
        {
            string aviso = TextoDeShafts.EncontroDasRotas(comum);
            if (aviso == null) return "";
            bool trecho = MaiorTrechoComumMm(comum.Trecho1) > 0;
            var outra = locais.FirstOrDefault(l => l != comum && Candidata(l) && Direta(l) &&
                (trecho ? MaiorTrechoComumMm(l.Trecho1) == 0 : TextoDeShafts.EncontroDasRotas(l) == null));
            if (outra == null) return " " + aviso;
            string sem = trecho ? "sem trecho coincidente" : "com chegadas distintas";
            string chegada = TextoDeShafts.EncontroDasRotas(outra);
            return $" {aviso} Compare {TextoDeShafts.DoLocal(outra)}, {sem} · {Medidas(outra)}." +
                (chegada == null ? "" : " " + chegada);
        }

        internal static bool MesmaChegada(IReadOnlyList<Rota> rotas)
        {
            var fins = rotas.Where(r => r.Pontos.Count > 0).Select(r => r.Pontos.Last()).ToList();
            return fins.Where((p, i) => fins.Take(i).Any(q => Medida.Horizontal(p, q) <= Medida.Epsilon)).Any();
        }

        // A cota de cada eixo e as conexões ainda precisam de conferência. Um cruzamento pontual não é um trecho.
        internal static double MaiorTrechoComumMm(IReadOnlyList<Rota> rotas)
        {
            double maior = 0;
            for (int i = 1; i < rotas.Count; i++)
            for (int j = 0; j < i; j++)
            {
                var p = rotas[i].Pontos;
                var q = rotas[j].Pontos;
                for (int a = 1; a < p.Count; a++)
                {
                    var origem = p[a - 1];
                    if (!(Unitario(Vetor(origem, p[a])) is Ponto eixo)) continue;
                    double fim = Medida.Horizontal(origem, p[a]);
                    for (int b = 1; b < q.Count; b++)
                    {
                        var de = Vetor(origem, q[b - 1]);
                        var ate = Vetor(origem, q[b]);
                        if (Math.Abs(Cross(eixo, de)) > Medida.Epsilon || Math.Abs(Cross(eixo, ate)) > Medida.Epsilon) continue;
                        double x = Dot(eixo, de), y = Dot(eixo, ate);
                        maior = Math.Max(maior, Math.Min(fim, Math.Max(x, y)) - Math.Max(0, Math.Min(x, y)));
                    }
                }
            }
            return maior <= Medida.Epsilon ? 0 : maior;
        }

        private sealed class Etapas : IProgress<double>
        {
            private readonly IProgress<double> _progresso;
            private readonly int _total;
            private int _feitas;
            internal Etapas(IProgress<double> progresso, int total) { _progresso = progresso; _total = total; }
            internal void Proxima() => _feitas++;
            public void Report(double value) => _progresso?.Report((_feitas + value) / _total);
        }
    }
}
