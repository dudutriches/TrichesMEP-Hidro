using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal sealed class LinhasDoTipo
    {
        private const double PertoDoBanheiroMm = 2500;
        private readonly PedidoPorAparelho _pedido;
        private readonly List<List<LugaresDoAparelho>> _grupos = new();
        private readonly List<(string Nome, RegiaoEmPlanta Area)> _banheiros = new();
        private readonly Dictionary<Aparelho, string> _perto = new();

        internal LinhasDoTipo(PedidoPorAparelho pedido) => _pedido = pedido;
        internal Dictionary<Aparelho, (string Aviso, bool Contar)> SemLugar { get; } = new();

        internal void Incluir(LugaresDoAparelho lugares, List<string> avisos)
        {
            var aparelho = lugares.Aparelho;
            var primeiro = lugares.Primeiro;
            var (nome, distanciaMm) = BanheiroMaisProximo(lugares);
            if (nome != null) _perto.Add(aparelho, nome);
            if (lugares.SemLugar)
            {
                string aviso = primeiro == null ? $"{aparelho.Nome}: nenhum vão a até 2 m nem canto livre a até 3 m."
                    : $"{aparelho.Nome}: nenhum canto desce. O mais perto: {TextoDaDescida.Motivo(primeiro.Descida)}.";
                if (nome != null) aviso += $" O lugar de {nome} fica a {Numero(distanciaMm / 1000, "0.00")} m.";
                SemLugar.Add(aparelho, (aviso, nome == null));
                avisos.Add(aviso);
            }
            if (primeiro == null) return;
            var grupo = _grupos.FirstOrDefault(g => g[0].Shaft == lugares.Shaft &&
                (lugares.Shaft != null || g[0].Primeiro.Local.Sobrepoe(primeiro.Local.Retangulo)));
            if (grupo == null)
            {
                grupo = new List<LugaresDoAparelho>();
                _grupos.Add(grupo);
                // Os chuveiros são os primeiros, antes de qualquer pia ou serviço.
                if (aparelho.Tipo == TipoDeAparelho.Chuveiro)
                    _banheiros.Add((aparelho.Nome, new RegiaoEmPlanta(primeiro.Local.Retangulo)));
            }
            // A linha sai no lugar do primeiro: quem já tem o shaft vem antes de quem só caiu em cima dele.
            if (lugares.Atendido && grupo.Count > 0 && !grupo[0].Atendido) grupo.Insert(0, lugares);
            else grupo.Add(lugares);
        }

        private (string Nome, double DistanciaMm) BanheiroMaisProximo(LugaresDoAparelho lugares)
        {
            var a = lugares.Aparelho;
            if (a.Clicado || a.Tipo is not (TipoDeAparelho.Pia or TipoDeAparelho.Servico) || lugares.Vao?.DoVizinho == false)
                return default;
            return _banheiros.Select(b => (b.Nome, Distancia: Medida.SemRuido(a.Pontos.Min(p => b.Area.DistanciaMm(p)))))
                .Where(b => b.Distancia < PertoDoBanheiroMm).OrderBy(b => b.Distancia).FirstOrDefault();
        }

        internal List<LocalAnalisado> Montar(IReadOnlyList<LocalAnalisado> meus, CancellationToken cancelar)
        {
            var locais = new List<LocalAnalisado>();
            foreach (var grupo in _grupos)
            {
                cancelar.ThrowIfCancellationRequested();
                var aparelhos = grupo.Select(g => g.Aparelho).ToList();
                string pertoDe = aparelhos.All(_perto.ContainsKey) ? _perto[aparelhos[0]] : null;
                var primeiro = grupo[0].Primeiro;
                locais.Add(NoModelo(grupo, primeiro.Linha(_pedido, aparelhos, pertoDe, evita: grupo[0].Evitada)));
                foreach (var lugares in grupo)
                {
                    string nome = lugares == grupo[0] ? "outro canto" : "outro canto de " + lugares.Aparelho.Nome;
                    foreach (var outra in lugares.Alternativas())
                    {
                        if (grupo.Count > 1 && primeiro.Local.Sobrepoe(outra.Local.Retangulo)) continue;
                        // Um enchimento já reservado na linha principal não é um segundo lugar.
                        if (_grupos.Any(g => g[0].Primeiro.Local.Coincide(outra.Local.Retangulo))) continue;
                        bool solta = outra == lugares.Solta;
                        locais.Add(outra.Linha(_pedido, new[] { lugares.Aparelho }, pertoDe,
                            solta ? lugares.Aparelho.Nome + " na mesma parede" : nome, solta ? lugares.Primeiro : null));
                    }
                }
            }
            locais.AddRange(meus);
            return locais.OrderBy(l => l.Lugar.PertoDe != null).Select(MarcarExistente).ToList();
        }

        internal IEnumerable<LocalAnalisado> MeusPontos(GeradorDeCandidatos gerador, CancellationToken cancelar)
        {
            var meus = new List<LocalDeShaft>();
            foreach (var ponto in _pedido.PontosDoUsuario)
            {
                cancelar.ThrowIfCancellationRequested();
                var local = gerador.DoUsuario(ponto, _pedido.Dimensoes(TipoDeAparelho.Chuveiro));
                if (meus.Any(m => m.Coincide(local.Retangulo))) continue;
                meus.Add(local);
                var verificacao = gerador.VerificarNoTipo(local);
                var lugar = new LugarNoTipo($"Meu ponto {meus.Count}", Array.Empty<Aparelho>(), null, false, false, null);
                var tubos = OpcaoDoTipo.Tubos(_pedido, new[] { TipoDeAparelho.Chuveiro }, false);
                var descida = verificacao.Motivo == MotivoDeDescarte.Nenhum
                    ? DescidaReta.NaMelhorPosicao(local, tubos, ponto, _pedido.Caminho) : null;
                yield return new LocalAnalisado(local, verificacao, Array.Empty<Rota>(), null, verificacao.Fatos, 0, descida, lugar);
            }
        }

        private static LocalAnalisado NoModelo(List<LugaresDoAparelho> grupo, LocalAnalisado linha)
        {
            var shaft = grupo[0].Shaft;
            if (shaft == null) return linha;
            var sem = grupo.Where(g => !g.Atendido).Select(g => g.Aparelho).ToList();
            return linha.ComoInserido(shaft.Codigo, sem.Count == 0 ? null
                : TextoDosInseridos.SoParte(shaft, grupo.Where(g => g.Atendido).Select(g => g.Aparelho), sem));
        }

        private LocalAnalisado MarcarExistente(LocalAnalisado linha)
        {
            if (linha.Verificacao.JaInserido != null) return linha;
            var existente = _pedido.Existentes.Where(e => e.Situacao != SituacaoDoShaft.Descartado && linha.Local.Sobrepoe(e.Retangulo))
                .OrderByDescending(e => linha.Local.AreaEmComumMm2(e.Retangulo)).FirstOrDefault();
            return existente == null ? linha : linha.ComoInserido(existente.Codigo, AConferir(linha, existente), soPeloLugar: true);
        }

        private static string AConferir(LocalAnalisado linha, ShaftExistente ocupante)
        {
            if (!ClassificacaoDeShaft.Principal(linha)) return null;
            if (ocupante.Identidade != null) return TextoDosInseridos.DeOutroAparelho(ocupante, linha);
            var dentro = new RegiaoEmPlanta(ocupante.Retangulo);
            return linha.Descida?.Tubos.Any(t => dentro.DistanciaComSinalMm(t.Centro) > Medida.Epsilon - t.ExternoMm / 2) == true
                ? TextoDosInseridos.ForaDoLugar(ocupante, linha) : null;
        }
    }
}
