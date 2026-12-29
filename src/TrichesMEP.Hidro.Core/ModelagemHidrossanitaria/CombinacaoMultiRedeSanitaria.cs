using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using CustoDeRede = System.ValueTuple<int, int, double, int, double>;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        private static IReadOnlyList<AlternativaSanitaria> GerarMultiRedeComDestinoOuRumo(IReadOnlyList<PecaSanitaria> pecas,
            IGrouping<TipoTrechoSanitario, PecaSanitaria>[] grupos, PecaSanitaria[] saidas,
            Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> entradas, IReadOnlyList<DestinoSanitario> alvos,
            Ponto? rumo, List<string> pendencias, CancellationToken cancelar)
        {
            var alvoEsgoto = alvos.FirstOrDefault(d => d.Rede == TipoTrechoSanitario.Esgoto);
            if (alvoEsgoto != null && EhParBaciaECaixaNoEsgoto(grupos))
            {
                var secundarios = grupos.Where(g => g.Key != TipoTrechoSanitario.Esgoto).OrderBy(g => g.Key);
                var bancos = MontarBancosSecundarios(secundarios, saidas, cargas, entradas, alvos, rumo);
                var combinadas = CombinarParDeEsgotoComRedesSecundarias(pecas, alvoEsgoto, alvos, pendencias, bancos, cancelar, out bool completa);
                if (completa) return combinadas;
                if (combinadas.Count != 0)
                {
                    try { combinadas.AddRange(TodasDeUmaVez()); }
                    catch (ArgumentException) { /* A recusa do outro caminho não invalida as opções já combinadas. */ }
                    return combinadas;
                }
            }
            return TodasDeUmaVez();

            IReadOnlyList<AlternativaSanitaria> TodasDeUmaVez() =>
                SemTuboIngreme(pecas, CombinarRedesPadraoPorLado(grupos, saidas, cargas, entradas, alvos, rumo, pendencias, cancelar));
        }

        private static bool EhParBaciaECaixaNoEsgoto(IEnumerable<IGrouping<TipoTrechoSanitario, PecaSanitaria>> grupos)
        {
            var esgoto = grupos.FirstOrDefault(g => g.Key == TipoTrechoSanitario.Esgoto);
            return esgoto != null && esgoto.Count() == 2 && esgoto.Any(p => p.Tipo == TipoPecaSanitaria.Bacia) &&
                esgoto.Any(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada);
        }

        private static IReadOnlyList<AlternativaSanitaria> CombinarRedesPadraoPorLado(
            IEnumerable<IGrouping<TipoTrechoSanitario, PecaSanitaria>> grupos, PecaSanitaria[] saidas,
            Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> entradas, IReadOnlyList<DestinoSanitario> alvos,
            Ponto? rumo, List<string> pendencias, CancellationToken cancelar)
        {
            var alternativas = new List<AlternativaSanitaria>();
            var recusas = new List<string>();
            foreach (int lado in new[] { 1, -1 })
            {
                cancelar.ThrowIfCancellationRequested();
                string nome = "Ramal comum pelo lado " + (lado == 1 ? "A" : "B");
                try
                {
                    var rede = CombinarRedesComDestino(grupos, saidas, cargas, entradas, alvos, lado, rumo);
                    alternativas.Add(new AlternativaSanitaria(nome, rede, pendencias) { DestinosAtendidos = alvos });
                }
                catch (ArgumentException e) { recusas.Add(nome + " — " + e.Message); }
            }
            if (alternativas.Count == 0)
                throw new ArgumentException((alvos.Count > 0 ? "Nenhuma das rotas avaliadas chegou a todos os destinos selecionados. " : "") +
                    string.Join(" ", recusas));
            pendencias.AddRange(recusas);
            return alternativas.AsReadOnly();
        }

        private static List<AlternativaSanitaria> CombinarParDeEsgotoComRedesSecundarias(
            IReadOnlyList<PecaSanitaria> pecas, DestinoSanitario alvoEsgoto, IReadOnlyList<DestinoSanitario> alvos,
            List<string> pendencias, ColetorDeBancoSecundario[] bancos, CancellationToken cancelar, out bool completa)
        {
            // As peças encaminhadas às entradas da caixa também participam do cálculo do banheiro.
            var pecasEsgoto = pecas.Where(p => Rede(p) == TipoTrechoSanitario.Esgoto).ToArray();
            var opcoes = GerarComRumoResolvido(pecasEsgoto, new[] { alvoEsgoto }, null, cancelar);
            var livres = opcoes.Select(o => (Opcao: o, Rede: EscolherSecundariasSemChoque(o.Trechos, bancos)))
                .Where(p => p.Rede != null).ToArray();
            // A janela mostra uma opção por nome: conta como perdida a que não sobrou em nenhuma geometria.
            int total = opcoes.Select(o => o.Nome).Distinct().Count(), ficaram = livres.Select(p => p.Opcao.Nome).Distinct().Count();
            completa = ficaram == total;
            if (!completa)
                pendencias.Add($"{total - ficaram} de {total} opções do banheiro ficaram fora da lista: as outras redes da seleção interferem nelas." +
                    (ficaram == 0 ? " A lista traz só a rede montada junto com elas." : ""));
            var combinadas = new List<AlternativaSanitaria>(livres.Length);
            foreach (var (opcao, rede) in livres)
            {
                var esgoto = opcao.FaltaDeQueda == null ? opcao :
                    opcao.ComQueda(opcao.FaltaDeQueda.ComAsOutrasRedes(trechos => EscolherSecundariasSemChoque(trechos, bancos)));
                combinadas.Add(MontarAlternativaCombinada(esgoto, rede, alvos, pendencias));
            }
            return combinadas;
        }

        private static AlternativaSanitaria MontarAlternativaCombinada(AlternativaSanitaria esgoto,
            List<TrechoSanitario> rede, IReadOnlyList<DestinoSanitario> alvos, List<string> pendencias)
        {
            var notas = esgoto.Pendencias.Concat(pendencias).Distinct().ToList();
            return new AlternativaSanitaria(esgoto.Nome, rede, notas)
            {
                DeficitBolsasMm = esgoto.DeficitBolsasMm, ReducaoNaJuncao = esgoto.ReducaoNaJuncao,
                DesenhoDoProjetista = esgoto.DesenhoDoProjetista, FaltaDeQueda = esgoto.FaltaDeQueda, AvisosDeTuboIngreme = esgoto.AvisosDeTuboIngreme,
                DestinosAtendidos = esgoto.DestinoSemQueda == null ? alvos : alvos.Where(d => d != esgoto.DestinoSemQueda).ToArray()
            };
        }

        private static ColetorDeBancoSecundario[] MontarBancosSecundarios(
            IEnumerable<IGrouping<TipoTrechoSanitario, PecaSanitaria>> secundarios, PecaSanitaria[] saidas,
            Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> entradas, IReadOnlyList<DestinoSanitario> alvos, Ponto? rumo)
        {
            var bancos = secundarios.Select(g => AvaliarGrupoSecundario(g, saidas, cargas, entradas, alvos, rumo)).ToArray();
            CustoDeRede minimo = default;
            for (int i = bancos.Length - 1; i >= 0; i--)
            {
                bancos[i].MinimoRestante = minimo;
                minimo = SomarCustos(bancos[i].Rotas[0].Custo, minimo);
            }
            return bancos;
        }

        private static ColetorDeBancoSecundario AvaliarGrupoSecundario(IGrouping<TipoTrechoSanitario, PecaSanitaria> grupo,
            PecaSanitaria[] saidas, Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> entradas,
            IReadOnlyList<DestinoSanitario> alvos, Ponto? rumo)
        {
            var banco = new ColetorDeBancoSecundario(grupo.Key, saidas, alvos, rumo);
            var pecas = grupo.ToArray();
            var fixas = entradas.Where(t => t.Tipo == grupo.Key).ToList();
            foreach (int lado in new[] { 1, -1 })
                GerarCandidatasDoGrupoSecundario(banco, pecas, cargas, fixas, lado);
            if (banco.Orientar && banco.Rotas.All(r => r.Custo.Item1 > 0))
                foreach (int lado in new[] { 1, -1 })
                    foreach (var r in SaidasOrientadas(pecas, cargas, fixas, grupo.Key, lado, rumo.Value, SaidasProlongadas))
                        banco.Registrar(r);
            banco.Ordenar();
            return banco;
        }

        private static void GerarCandidatasDoGrupoSecundario(ColetorDeBancoSecundario banco, PecaSanitaria[] pecas,
            Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> fixas, int lado)
        {
            if (pecas.Length == 1 && banco.Destino != null)
                TentarSaidaDiretaIsolada(banco, pecas[0], cargas[pecas[0]], lado);
            if (banco.Orientar)
                foreach (var r in SaidasOrientadas(pecas, cargas, fixas, banco.Rede, lado, banco.Rumo.Value,
                    SaidaDireta, motivo => banco.Motivo = motivo)) banco.Registrar(r);
            foreach (var (eixo, compacto, giro) in VariantesDaBateria(EixosDaBateria(pecas)))
            {
                var ramal = new List<TrechoSanitario>(fixas);
                try { TracarGrupo(pecas, cargas, lado, giro, banco.Rede, ramal, compacto, eixo, emPlanta: banco.Orientar); }
                catch (ArgumentException e) { banco.Motivo = e.Message; continue; }
                banco.Registrar(ramal);
            }
        }

        private static void TentarSaidaDiretaIsolada(ColetorDeBancoSecundario banco, PecaSanitaria p, double carga, int lado)
        {
            if (!(p.DirecaoSaida is Ponto eixo) || Math.Abs(eixo.Z) >= 0.05 || carga > MaximoUhcSemBacia) return;
            int dn = DnRamal(carga, Diametro(p));
            double h = Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y);
            double ux = eixo.X / h, uy = eixo.Y / h;
            double queda = Math.Max(DeclividadeRamal.MinimoUsual(dn), -100 * eixo.Z / h);
            var tomada = Avancar(p.SaidaMm, ux, uy, 3 * dn, queda);
            var direta = new List<TrechoSanitario>
            {
                new TrechoSanitario(p.SaidaMm, tomada, dn, carga, banco.Rede, p.Id),
                new TrechoSanitario(tomada, Avancar(tomada, ux, uy, 600, queda), dn, carga, banco.Rede, null)
            };
            Ventilar(tomada, -lado * uy, lado * ux, DnVentilacao(carga, comBacia: false), carga, p.Id, direta);
            banco.Registrar(direta);
        }

        private sealed class ColetorDeBancoSecundario
        {
            internal readonly TipoTrechoSanitario Rede;
            internal readonly DestinoSanitario Destino;
            internal readonly Ponto? Rumo;
            internal bool Orientar => Rumo.HasValue && Destino == null;
            internal List<(List<TrechoSanitario> Trechos, CustoDeRede Custo)> Rotas = new();
            internal CustoDeRede MinimoRestante;
            internal string Motivo;
            private readonly PecaSanitaria[] _saidas;
            private readonly IReadOnlyList<DestinoSanitario> _alvos;
            private readonly RecusasDeChegada _recusas = new();
            private string _recusaDaTomada;

            internal ColetorDeBancoSecundario(TipoTrechoSanitario rede, PecaSanitaria[] saidas,
                IReadOnlyList<DestinoSanitario> alvos, Ponto? rumo)
            {
                Rede = rede; Rumo = rumo; _saidas = saidas; _alvos = alvos;
                Destino = alvos.FirstOrDefault(d => d.Rede == rede);
            }

            internal void Registrar(List<TrechoSanitario> ramal)
            {
                var recusa = ConferirTomadas(ramal, _saidas);
                if (recusa != null) { Motivo = _recusaDaTomada = recusa; return; }
                if (Orientar && !TentarOrientarSaida(ramal, Rede, Rumo.Value)) return;
                if (Destino != null ? !LigarDestino(ramal, Destino, _recusas) : InterferenciaSanitaria.TemChoque(ramal)) return;
                if (Rotas.Any(r => MesmaRota(r.Trechos, ramal))) return;
                Rotas.Add((ramal, CustoParaEscolha(ramal, _saidas, Rumo.HasValue, Orientar ? _alvos : null)));
            }

            private static bool MesmaRota(List<TrechoSanitario> a, List<TrechoSanitario> b) =>
                a.Count == b.Count && a.Zip(b, (x, y) => x.Tipo == y.Tipo && x.PecaId == y.PecaId &&
                    x.InicioMm.Equals(y.InicioMm) && x.FimMm.Equals(y.FimMm) && x.DnMm == y.DnMm).All(igual => igual);

            internal void Ordenar()
            {
                if (Rotas.Count == 0)
                    throw new ArgumentException("Nenhuma das rotas avaliadas chegou a todos os destinos selecionados. " +
                        ComRecusaDaTomada(_recusas.Motivo ?? $"Rede {Rede}: {Motivo ?? "as tubulações interferem entre si."}", _recusaDaTomada));
                Rotas = Rotas.OrderBy(r => r.Custo).ToList();
            }
        }

        private static CustoDeRede SomarCustos(CustoDeRede a, CustoDeRede b) =>
            (a.Item1 + b.Item1, a.Item2 + b.Item2, a.Item3 + b.Item3, a.Item4 + b.Item4, a.Item5 + b.Item5);

        private static List<TrechoSanitario> EscolherSecundariasSemChoque(IReadOnlyList<TrechoSanitario> esgoto,
            ColetorDeBancoSecundario[] bancos)
        {
            (List<TrechoSanitario> Trechos, CustoDeRede Custo) melhor = default;
            BuscarSecundarias(bancos, 0, new List<TrechoSanitario>(esgoto), default, ref melhor);
            return melhor.Trechos;
        }

        private static void BuscarSecundarias(ColetorDeBancoSecundario[] bancos, int i, List<TrechoSanitario> combinacao,
            CustoDeRede custo, ref (List<TrechoSanitario> Trechos, CustoDeRede Custo) melhor)
        {
            if (i == bancos.Length)
            {
                melhor = (combinacao.ToList(), custo);
                return;
            }
            var banco = bancos[i];
            foreach (var rota in banco.Rotas)
            {
                var proximo = SomarCustos(custo, rota.Custo);
                if (melhor.Trechos != null && SomarCustos(proximo, banco.MinimoRestante).CompareTo(melhor.Custo) >= 0) break;
                int inicio = combinacao.Count;
                combinacao.AddRange(rota.Trechos);
                if (!InterferenciaSanitaria.TemChoque(combinacao, inicio))
                    BuscarSecundarias(bancos, i + 1, combinacao, proximo, ref melhor);
                combinacao.RemoveRange(inicio, rota.Trechos.Count);
            }
        }
    }
}
