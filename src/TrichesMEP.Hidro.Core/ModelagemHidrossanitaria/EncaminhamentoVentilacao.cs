using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class ColunaVentilacao
    {
        public ColunaVentilacao(int id, Ponto baseMm, double topoMm, double dnMm)
        { Id = id; BaseMm = baseMm; TopoMm = topoMm; DnMm = dnMm; }
        public int Id { get; }
        public Ponto BaseMm { get; }
        public double TopoMm { get; }
        public double DnMm { get; }
    }

    public static class EncaminhamentoVentilacao
    {
        // Limite da pesquisa local de colunas para estas prévias, em mm.
        public const double AlcanceMm = 6000;

        // Regras do encaixe na coluna, conferidas também pelas saídas da alça (SaidasDaAlca).
        internal static double AfastamentoMinimo(double dnEspera, double dnColuna) => Math.Max(2 * dnEspera, (dnEspera + dnColuna) / 2);
        internal static double MargemNasPontas(double dnColuna) => 2 * dnColuna;
        internal static double EspacamentoEntreChegadas(double dnColuna) => 3 * dnColuna;

        public static IReadOnlyList<AlternativaSanitaria> ProporComSaidas(AlternativaSanitaria alternativa,
            double? topoAparelhosMm, IReadOnlyList<ColunaVentilacao> colunas, string sistemasComClasseSanitaria = null)
        {
            var redes = VariarSaidas(alternativa, topoAparelhosMm, colunas, sistemasComClasseSanitaria, out var recusa);
            if (recusa != null) throw new ArgumentException(recusa);
            return redes;
        }

        // Manter os índices das implantações mesmo quando as alças de uma delas não cabem.
        public static IReadOnlyList<IReadOnlyList<AlternativaSanitaria>> ProporParaImplantacoes(
            IReadOnlyList<AlternativaSanitaria> alternativas, double? topoAparelhosMm,
            IReadOnlyList<ColunaVentilacao> colunas, string sistemasComClasseSanitaria = null)
        {
            var redes = new List<IReadOnlyList<AlternativaSanitaria>>();
            var recusas = new List<string>();
            foreach (var alternativa in alternativas)
            {
                redes.Add(VariarSaidas(alternativa, topoAparelhosMm, colunas, sistemasComClasseSanitaria, out var recusa));
                if (recusa != null) recusas.Add(recusa);
            }
            if (recusas.Count > 0 && recusas.Count == redes.Count)
                throw new ArgumentException(string.Join(" ",recusas.Distinct()));
            return redes;
        }

        private static IReadOnlyList<AlternativaSanitaria> VariarSaidas(AlternativaSanitaria alternativa,
            double? topoAparelhosMm, IReadOnlyList<ColunaVentilacao> colunas, string sistemasComClasseSanitaria, out string recusa)
        {
            var receptores = new Dictionary<TrechoSanitario,int>();
            var encaminhada = Propor(alternativa, topoAparelhosMm, colunas, sistemasComClasseSanitaria, receptores);
            var variantes = SaidasDaAlca.Variar(alternativa, encaminhada, colunas, receptores, out recusa);
            foreach (var variante in variantes)
            {
                variante.DeficitBolsasMm = alternativa.DeficitBolsasMm;
                variante.ReducaoNaJuncao = alternativa.ReducaoNaJuncao;
                variante.EsperasSemColuna = encaminhada.EsperasSemColuna;
            }
            return variantes;
        }

        public static AlternativaSanitaria Propor(AlternativaSanitaria alternativa, double? topoAparelhosMm,
            IReadOnlyList<ColunaVentilacao> colunas)
            => Propor(alternativa, topoAparelhosMm, colunas, null);

        public static AlternativaSanitaria Propor(AlternativaSanitaria alternativa, double? topoAparelhosMm,
            IReadOnlyList<ColunaVentilacao> colunas, string sistemasComClasseSanitaria)
            => Propor(alternativa, topoAparelhosMm, colunas, sistemasComClasseSanitaria, null);

        private static AlternativaSanitaria Propor(AlternativaSanitaria alternativa, double? topoAparelhosMm,
            IReadOnlyList<ColunaVentilacao> colunas, string sistemasComClasseSanitaria, Dictionary<TrechoSanitario,int> receptores)
        {
            var trechos = alternativa.Trechos.ToList();
            var pendencias = alternativa.Pendencias.ToList();
            var ventilacao = trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            var origens = new HashSet<Ponto>(ventilacao.Select(t => t.InicioMm));
            var terminais = ventilacao.Where(t => !origens.Contains(t.FimMm)).ToArray();
            if (!Medida.Finito(topoAparelhosMm))
            {
                pendencias.Add("A cota de pelo menos um aparelho está indisponível. Defina a altura de transbordamento antes de ligar a ventilação à coluna.");
                return new AlternativaSanitaria(alternativa.Nome, trechos, pendencias)
                    { DestinosAtendidos = alternativa.DestinosAtendidos, EsperasSemColuna = terminais.Length };
            }
            var validas = colunas.Where(c => c != null && Medida.Finito(c.BaseMm) && Medida.Finito(c.TopoMm) &&
                Medida.Positivo(c.DnMm) && c.TopoMm > c.BaseMm.Z).ToArray();
            var volumes = validas.Select(c => new TrechoSanitario(c.BaseMm,
                new Ponto(c.BaseMm.X, c.BaseMm.Y, c.TopoMm), c.DnMm, 0, TipoTrechoSanitario.Ventilacao, c.Id)).ToArray();
            var esperas = terminais
                .Select(t => new { Trecho = t, Opcoes = Opcoes(t, topoAparelhosMm.Value, validas).ToArray() })
                .OrderBy(e => e.Opcoes.Length).ThenBy(e => e.Trecho.FimMm.Z)
                .ThenBy(e => e.Trecho.FimMm.X).ThenBy(e => e.Trecho.FimMm.Y).ThenBy(e => e.Trecho.PecaId).ToArray();
            var ligacoes = new Dictionary<int, List<double>>();
            int propostas = 0;
            foreach (var espera in esperas)
            {
                foreach (var opcao in espera.Opcoes)
                {
                    var coluna = opcao.Coluna;
                    if (!ligacoes.TryGetValue(coluna.Id, out var ocupadas)) ocupadas = new List<double>();
                    var ensaio = trechos.Concat(volumes.Where(v => v.PecaId != coluna.Id)).ToList();
                    int inicio = ensaio.Count;
                    bool ligada = false;
                    foreach (double altura in CotasLivres(opcao, espera.Trecho, ocupadas, ensaio))
                    {
                        AcrescentarRota(ensaio, espera.Trecho, opcao, altura);
                        if (!InterferenciaSanitaria.TemChoque(ensaio, inicio))
                        {
                            trechos.AddRange(ensaio.Skip(inicio));
                            ocupadas.Add(altura);
                            ocupadas.Sort();
                            ligacoes[coluna.Id] = ocupadas;
                            if (receptores != null) receptores.Add(espera.Trecho,coluna.Id);
                            propostas++;
                            ligada = true;
                            break;
                        }
                        ensaio.RemoveRange(inicio, ensaio.Count - inicio);
                    }
                    if (ligada) break;
                }
            }
            if (propostas > 0)
                pendencias.Add("Ligação proposta à coluna de ventilação do modelo (ID " + string.Join(", ", ligacoes.Keys.OrderBy(i => i))
                    + "). Confirmar a borda de transbordamento real, a capacidade da coluna, as interferências e a continuidade até a cobertura.");
            if (propostas < esperas.Length)
            {
                int semOpcao = esperas.Count(e => e.Opcoes.Length == 0);
                if (validas.Length == 0)
                    pendencias.Add($"{semOpcao} espera(s) sem coluna de ventilação identificada na pesquisa de 6 m do modelo.");
                else if (semOpcao > 0)
                    pendencias.Add($"{semOpcao} espera(s) sem coluna de ventilação que atenda ao DN, ao alcance e à altura disponível para encaixe.");
                int semPassagem = esperas.Length - propostas - semOpcao;
                if (semPassagem > 0)
                    pendencias.Add($"{semPassagem} espera(s) sem coluna com passagem livre. As colunas candidatas atenderam ao DN e à altura, mas o traçado encontrou interferência ou espaçamento insuficiente entre tomadas.");
                if (!string.IsNullOrWhiteSpace(sistemasComClasseSanitaria))
                    pendencias.Add($"Na região pesquisada há tubo vertical em sistema de nome {sistemasComClasseSanitaria}, classificado como esgoto no Revit. Confira a classificação e o percurso conectado antes de usar esse tubo para a ventilação.");
            }
            return new AlternativaSanitaria(alternativa.Nome, trechos, pendencias)
                { DestinosAtendidos = alternativa.DestinosAtendidos, EsperasSemColuna = esperas.Length - propostas };
        }

        private readonly struct Opcao
        {
            internal Opcao(ColunaVentilacao coluna, double distancia, double diagonal, double inicioMinimo)
            {
                Coluna = coluna;
                Distancia = distancia;
                Diagonal = diagonal;
                Subida = (distancia - diagonal) * 0.01 + diagonal;
                Minima = Math.Max(inicioMinimo + Subida, coluna.BaseMm.Z + MargemNasPontas(coluna.DnMm));
                Maxima = coluna.TopoMm - MargemNasPontas(coluna.DnMm);
            }
            internal readonly ColunaVentilacao Coluna;
            internal readonly double Distancia, Diagonal, Subida, Minima, Maxima;
        }

        private static IEnumerable<Opcao> Opcoes(TrechoSanitario espera, double topo, IEnumerable<ColunaVentilacao> colunas)
        {
            // A inflexão fica pelo menos 150 mm acima da maior borda (NBR 8160, 4.3.16).
            double inicioMinimo = Math.Max(espera.FimMm.Z, topo + 150);
            double perna = 2 * espera.DnMm;
            foreach (var coluna in colunas.Where(c => c.DnMm + TracadoRamal.ToleranciaDeDnMm >= espera.DnMm)
                .OrderBy(c => RotaRamal.Horizontal(espera.FimMm, c.BaseMm)).ThenBy(c => c.Id))
            {
                double distancia = RotaRamal.Horizontal(espera.FimMm, coluna.BaseMm);
                double minimo = AfastamentoMinimo(espera.DnMm, coluna.DnMm);
                if (distancia < minimo - Medida.Epsilon || distancia > AlcanceMm + Medida.Epsilon) continue;
                // Num desvio curto, uma diagonal única evita um trecho sem espaço entre bolsas.
                double diagonal = distancia < 2 * perna - Medida.Epsilon ? distancia : perna;
                var opcao = new Opcao(coluna, distancia, diagonal, inicioMinimo);
                if (opcao.Minima <= opcao.Maxima) yield return opcao;
            }
        }

        private static IEnumerable<double> CotasLivres(Opcao opcao, TrechoSanitario espera,
            List<double> ocupadas, List<TrechoSanitario> obstaculos)
        {
            double espacamento = EspacamentoEntreChegadas(opcao.Coluna.DnMm);
            // Além do encaixe mais baixo, testar a passagem por cima dos tubos existentes e o limite do topo.
            var candidatas = new SortedSet<double> { opcao.Minima, opcao.Maxima };
            foreach (double ocupada in ocupadas)
            {
                double abaixo = ocupada - espacamento;
                if (abaixo > opcao.Minima && abaixo < opcao.Maxima) candidatas.Add(abaixo);
            }
            foreach (var t in obstaculos)
            {
                double acima = Math.Max(t.InicioMm.Z, t.FimMm.Z) + (espera.DnMm + t.DnMm) / 2 + opcao.Subida;
                if (acima > opcao.Minima && acima < opcao.Maxima) candidatas.Add(acima);
            }
            double ultima = double.NegativeInfinity;
            foreach (double candidata in candidatas)
            {
                double cota = candidata;
                foreach (double ocupada in ocupadas)
                    if (Math.Abs(cota - ocupada) < espacamento - Medida.Epsilon) cota = ocupada + espacamento;
                if (cota <= opcao.Maxima && cota > ultima + Medida.Epsilon)
                {
                    yield return cota;
                    ultima = cota;
                }
            }
        }

        private static void AcrescentarRota(List<TrechoSanitario> ensaio, TrechoSanitario espera, Opcao opcao, double cota)
        {
            var a = espera.FimMm;
            double z = cota - opcao.Subida;
            var alto = z > a.Z + Medida.Epsilon ? new Ponto(a.X, a.Y, z) : a;
            var chegada = new Ponto(opcao.Coluna.BaseMm.X, opcao.Coluna.BaseMm.Y, cota);
            void Adicionar(Ponto de, Ponto ate) => ensaio.Add(new TrechoSanitario(de, ate, espera.DnMm, espera.Uhc,
                TipoTrechoSanitario.Ventilacao, espera.PecaId));
            if (!alto.Equals(a)) Adicionar(a, alto);
            if (opcao.Diagonal < opcao.Distancia)
            {
                double fracao = opcao.Diagonal / opcao.Distancia;
                var curva = new Ponto(chegada.X - (chegada.X - a.X) * fracao,
                    chegada.Y - (chegada.Y - a.Y) * fracao, cota - opcao.Diagonal);
                Adicionar(alto, curva);
                Adicionar(curva, chegada);
            }
            else Adicionar(alto, chegada);
        }
    }
}
