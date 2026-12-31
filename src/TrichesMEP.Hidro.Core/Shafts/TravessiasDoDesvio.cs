using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Uma travessia por eixo e parede, mesmo que várias cordas ou sólidos do vínculo se encontrem.
    public sealed class TravessiasDoDesvio
    {
        private const double FolgaEstimadaMm = 50;
        private const double EncostadaMm = 50; // o reboco não separa o shaft da parede em que ele se apoia
        private readonly List<string> _curvas = new List<string>();
        private readonly List<string> _tubos = new List<string>();
        private readonly List<(EixoDoDesvio Eixo, Prisma Parede)> _comCurva = new List<(EixoDoDesvio, Prisma)>();

        private TravessiasDoDesvio() { }

        public int CurvasEmParede => _curvas.Count;
        public int Travessias => _curvas.Count + _tubos.Count;
        public int SemFolga { get; private set; }
        public double DeficitMm { get; private set; }
        /// <summary>Quanto o forro baixa e o que ainda falta sob o tubo. Nulo com o forro de hoje.</summary>
        internal string Rebaixo { get; private set; }

        public string Resumo => string.Join(" ", new[] { NasParedes, NoForro }.Where(t => t.Length > 0));

        internal string NoForro => Rebaixo ?? (SemFolga == 0 ? "" : $"Faltam até {Math.Ceiling(DeficitMm)} mm para a folga estimada de " +
            $"{FolgaEstimadaMm} mm sob o tubo para abraçadeiras e acesso.");

        internal string NasParedes
        {
            get
            {
                var avisos = new List<string>();
                if (_curvas.Count > 0) avisos.Add("Confira curvas e bolsas em " + TextoDaDescida.Lista(_curvas.Distinct()) + ".");
                if (_tubos.Count > 0) avisos.Add("Passagem de tubo em " + TextoDaDescida.Lista(_tubos.Distinct()) + ".");
                return string.Join(" ", avisos);
            }
        }

        public static TravessiasDoDesvio Conferir(OpcaoDeTransicao opcao)
        {
            if (opcao == null) throw new ArgumentNullException(nameof(opcao));
            var resultado = new TravessiasDoDesvio();
            var piso = opcao.Local.Descida.Caminho.Analisado.Pavimento;
            for (int i = 0; i < opcao.Simulacao.Eixos.Count; i++)
                resultado.Medir(opcao.Simulacao.Eixos[i], opcao.Local.Trecho1[i], piso, opcao.RebaixoMm);
            if (opcao.RebaixoMm > 0)
                resultado.Rebaixo = $"Baixa o forro {Numero(opcao.RebaixoMm)} mm em {opcao.Local.Descida.Caminho.Analisado.Nome}" +
                    (resultado.SemFolga == 0 ? "." : $" e ainda pede {Math.Ceiling(resultado.DeficitMm)} mm para abraçadeiras.");
            return resultado;
        }

        private void Medir(EixoDoDesvio eixo, Rota rota, PavimentoLido piso, double rebaixoMm)
        {
            // A sobra da rota já descontou a folga da grade, inclusive quando o forro precisa baixar.
            double falta = Medida.SemRuido(FolgaEstimadaMm - GradeDeRotas.FolgaDeObstaculoMm - rota.SobraMm - rebaixoMm);
            if (falta > Medida.Epsilon)
            {
                SemFolga++;
                DeficitMm = Math.Max(DeficitMm, falta);
            }

            var contatos = new Dictionary<string, bool>();
            var pontos = eixo.Tracado3D;
            double raio = 0;
            for (int i = 0; i + 1 < pontos.Count; i++) raio = Math.Max(raio, eixo.Raio(i, true));
            var (min, max) = GradeDeRotas.Caixa(pontos, raio);
            var caixa = ContornosEmPlanta.Retangulo(new Ponto(1, 0, 0), (min.X, max.X), (min.Y, max.Y));
            foreach (var parede in piso.Elementos)
            {
                // Inclui divisórias que avançam só alguns centímetros pelo teto ou pelo piso.
                if (parede.Categoria != CategoriaDoPrisma.ParedeLeve || parede.FundoMm >= piso.NivelAcimaMm - Medida.Epsilon ||
                    parede.TopoMm <= piso.NivelMm + Medida.Epsilon || caixa != null && !parede.Regiao.CaixaPertoDe(caixa, 0)) continue;
                string referencia = null;
                for (int i = 0; i + 1 < pontos.Count; i++)
                {
                    if (!Atinge(parede, pontos[i], pontos[i + 1], eixo.Raio(i, true))) continue;
                    referencia ??= RegrasDaLeitura.SemParte(parede.Referencia);
                    contatos.TryGetValue(referencia, out bool curva);
                    curva |= eixo.NaCurva(i);
                    contatos[referencia] = curva;
                    if (!curva) continue;
                    _comCurva.Add((eixo, parede));
                    break;
                }
            }
            foreach (var contato in contatos)
                (contato.Value ? _curvas : _tubos).Add(contato.Key);
        }

        /// <summary>As paredes que uma curva ou bolsa toca no meio do caminho. Todo shaft se apoia numa parede, e a curva que sai dele ou
        /// chega nele passa por ela como o tubo reto.</summary>
        internal IReadOnlyList<string> CurvasNoCaminho(OpcaoDeTransicao opcao) => _comCurva
            .Where(c => TocaNoCaminho(c.Eixo, c.Parede, opcao)).Select(c => RegrasDaLeitura.SemParte(c.Parede.Referencia)).Distinct().ToList();

        private static bool TocaNoCaminho(EixoDoDesvio eixo, Prisma parede, OpcaoDeTransicao opcao)
        {
            bool Apoia(LocalAnalisado shaft) => new RegiaoEmPlanta(shaft.Local.Retangulo).Lados
                .Any(l => parede.Regiao.Cobre(l.De, l.Ate, EncostadaMm));
            var pontos = eixo.Tracado3D;
            bool Percorre(int i) => !eixo.NaCurva(i) && Medida.Horizontal(pontos[i], pontos[i + 1]) > Medida.Epsilon;
            var trechos = Enumerable.Range(0, pontos.Count - 1).ToList();
            int primeiro = trechos.FindIndex(Percorre), ultimo = trechos.FindLastIndex(Percorre);
            bool naSaida = opcao.Origens.Any(Apoia), naChegada = Apoia(opcao.Local);
            return trechos.Any(i => eixo.NaCurva(i) && !(naSaida && (i < primeiro || primeiro < 0)) && !(naChegada && i > ultimo) &&
                Atinge(parede, pontos[i], pontos[i + 1], eixo.Raio(i, true)));
        }

        internal static bool Atinge(Prisma prisma, Ponto a, Ponto b, double raio)
        {
            // A rotação do vínculo pode transformar a tangência em uma penetração só de arredondamento.
            raio = Math.Max(0, raio - Medida.Epsilon);
            if (a.Z < b.Z) (a, b) = (b, a);
            double acima = prisma.TopoMm + raio, abaixo = prisma.FundoMm - raio;
            if (b.Z >= acima || a.Z <= abaixo) return false;
            // Um obstáculo baixo na partida não toca o tubo só porque ele desce mais adiante.
            if (a.Z > acima) a = NaCota(a, b, acima);
            if (b.Z < abaixo) b = NaCota(a, b, abaixo);
            if (!prisma.Regiao.Cobre(a, b, raio)) return false;
            if (prisma.Categoria != CategoriaDoPrisma.Piso || a.Z <= prisma.TopoMm && b.Z >= prisma.FundoMm) return true;

            // Perto da quina, aplicar o raio inteiro em Z e de novo em planta superestima o tubo.
            if (a.Z > prisma.TopoMm)
            {
                if (AtingeBorda(prisma.TopoMm)) return true;
                if (b.Z >= prisma.TopoMm) return prisma.Regiao.Contem(b);
                a = NaCota(a, b, prisma.TopoMm);
            }
            if (b.Z < prisma.FundoMm)
            {
                if (AtingeBorda(prisma.FundoMm)) return true;
                if (a.Z <= prisma.FundoMm) return prisma.Regiao.Contem(a);
                b = NaCota(a, b, prisma.FundoMm);
            }
            return prisma.Regiao.Cobre(a, b, raio);

            bool AtingeBorda(double z)
            {
                foreach (var (de, ate) in prisma.Regiao.Lados)
                    if (InterferenciaSanitaria.DistanciaQuadrada(a, b, new Ponto(de.X, de.Y, z),
                        new Ponto(ate.X, ate.Y, z)) < raio * raio) return true;
                return false;
            }
        }

        private static Ponto NaCota(Ponto a, Ponto b, double z)
        {
            double t = (z - a.Z) / (b.Z - a.Z);
            return new Ponto(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, z);
        }
    }
}
