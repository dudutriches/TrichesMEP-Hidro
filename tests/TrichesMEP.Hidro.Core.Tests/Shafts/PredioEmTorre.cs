using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Torre dos testes da descida, de 3 em 3 m: Subsolo, em −3000, Térreo, Primeiro, Tipo 2, Tipo 3, que é o analisado, e
    /// Cobertura. Todo pavimento tem a mesma laje e o mesmo banheiro, com as mesmas referências. Cada variação devolve uma torre
    /// nova.</summary>
    internal sealed class PredioEmTorre
    {
        internal const string Subsolo = "Subsolo", Terreo = "Térreo", Primeiro = "Primeiro", Tipo2 = "Tipo 2", Tipo3 = "Tipo 3";
        private const double PeDireitoMm = 3000;
        private static readonly string[] DeBaixoParaCima = { Subsolo, Terreo, Primeiro, Tipo2, Tipo3, "Cobertura" };

        // Em cotas absolutas. O pavimento é o da laje de piso em que o elemento foi posto.
        private IReadOnlyList<(string Pavimento, Prisma Elemento)> _elementos;
        private IReadOnlyList<PecaLida> _pecas = new PecaLida[0];
        private IReadOnlyList<(string Pavimento, RegiaoEmPlanta Regiao)> _vagas = new (string, RegiaoEmPlanta)[0];
        private IReadOnlyList<(string Pavimento, RegiaoEmPlanta Regiao)> _areasSemShaft = new (string, RegiaoEmPlanta)[0];
        private IReadOnlyList<RegiaoEmPlanta> _areasSemTubo = new RegiaoEmPlanta[0];

        private PredioEmTorre(IReadOnlyList<(string, Prisma)> elementos) => _elementos = elementos;

        internal static PredioEmTorre Padrao() => new PredioEmTorre(
            DeBaixoParaCima.SelectMany(p => NoNivel(p, Banheiro().Append(Laje()))).ToList());

        /// <summary>A laje de um pavimento, com as aberturas dadas.</summary>
        internal static Prisma Laje(params Ponto[][] aberturas) => new Prisma(Referencia(CategoriaDoPrisma.Laje, 1),
            CategoriaDoPrisma.Laje, new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000), aberturas), -150, 0);

        /// <summary>As quatro paredes e a porta do banheiro, de 1600 × 2400 mm por dentro.</summary>
        internal static Prisma[] Banheiro() => new[]
        {
            Elemento(CategoriaDoPrisma.ParedeLeve, 11, 0, 0, 1900, 150, 0, 2850),
            Elemento(CategoriaDoPrisma.ParedeLeve, 12, 0, 2550, 1900, 2700, 0, 2850),
            Elemento(CategoriaDoPrisma.ParedeLeve, 13, 0, 150, 150, 2550, 0, 2850),
            Elemento(CategoriaDoPrisma.ParedeLeve, 14, 1750, 150, 1900, 2550, 0, 2850),
            Elemento(CategoriaDoPrisma.PortaOuJanela, 20, 200, 0, 900, 150, 0, 2100),
        };

        /// <summary>Com a referência que o leitor daria: "Viga 7 (EST)", "Porta ou janela 30 (ARQ)".</summary>
        internal static Prisma Elemento(CategoriaDoPrisma categoria, int id, double x0, double y0, double x1, double y1,
            double fundoMm, double topoMm) =>
            PredioFicticio.Bloco(Referencia(categoria, id), categoria, x0, y0, x1, y1, fundoMm, topoMm);

        /// <summary>Com a referência que o leitor daria: "Bacia 88 (ARQ)".</summary>
        internal static PecaLida Peca(TipoDePeca tipo, double x0, double y0, double x1, double y1, int id = 88) => new PecaLida(tipo,
            Regiao(x0, y0, x1, y1), 0, 800, RegrasDaLeitura.Referencia(tipo, id.ToString(), "ARQ"));

        internal static RegiaoEmPlanta Regiao(double x0, double y0, double x1, double y1) =>
            new RegiaoEmPlanta(PredioFicticio.Retangulo(x0, y0, x1, y1));

        internal static Ponto Girado(Ponto ponto, double graus, Ponto centro)
        {
            double angulo = graus * Math.PI / 180, x = ponto.X - centro.X, y = ponto.Y - centro.Y;
            return new Ponto(centro.X + x * Math.Cos(angulo) - y * Math.Sin(angulo),
                centro.Y + x * Math.Sin(angulo) + y * Math.Cos(angulo), 0);
        }

        /// <summary>Com estes elementos no pavimento, cada um no lugar do que tiver a mesma referência. As cotas partem do nível
        /// dele.</summary>
        internal PredioEmTorre Com(string pavimento, params Prisma[] elementos) => Copia(torre => torre._elementos = _elementos
            .Where(e => e.Pavimento != pavimento || elementos.All(novo => novo.Referencia != e.Elemento.Referencia))
            .Concat(NoNivel(pavimento, elementos)).ToList());

        /// <summary>O pavimento só com estes elementos.</summary>
        internal PredioEmTorre So(string pavimento, params Prisma[] elementos) => Copia(torre => torre._elementos = _elementos
            .Where(e => e.Pavimento != pavimento).Concat(NoNivel(pavimento, elementos)).ToList());

        internal PredioEmTorre Com(string pavimento, params PecaLida[] pecas) => Copia(torre => torre._pecas = _pecas
            .Concat(pecas.Select(p => new PecaLida(p.Tipo, p.Corpo, p.FundoMm + NivelMm(pavimento), p.TopoMm + NivelMm(pavimento),
                p.Referencia, p.Frente))).ToList());

        internal PredioEmTorre ComVaga(string pavimento, RegiaoEmPlanta vaga) =>
            Copia(torre => torre._vagas = _vagas.Append((pavimento, vaga)).ToList());

        internal PredioEmTorre ComAreaSemShaft(string pavimento, RegiaoEmPlanta area) =>
            Copia(torre => torre._areasSemShaft = _areasSemShaft.Append((pavimento, area)).ToList());

        internal PredioEmTorre ComAreaSemTubo(RegiaoEmPlanta area) =>
            Copia(torre => torre._areasSemTubo = _areasSemTubo.Append(area).ToList());

        /// <summary>O prédio inteiro, com cada ponto levado para outro lugar em planta: girado, deslocado ou os dois.</summary>
        /// <param name="quais">Só estes elementos, com as peças, as vagas e as áreas. Nulo leva todos.</param>
        internal PredioEmTorre Movido(Func<Ponto, Ponto> mover, Func<Prisma, bool> quais = null)
        {
            RegiaoEmPlanta Mover(RegiaoEmPlanta regiao) => new RegiaoEmPlanta(regiao.Contorno.Select(mover).ToList(),
                regiao.Furos.Select(furo => furo.Select(mover).ToList()).ToList());
            return Copia(torre =>
            {
                torre._elementos = _elementos.Select(e => quais?.Invoke(e.Elemento) == false ? e : (e.Pavimento,
                    new Prisma(e.Elemento.Referencia, e.Elemento.Categoria, Mover(e.Elemento.Regiao), e.Elemento.FundoMm,
                        e.Elemento.TopoMm))).ToList();
                torre._pecas = _pecas.Select(p => new PecaLida(p.Tipo, Mover(p.Corpo), p.FundoMm, p.TopoMm, p.Referencia,
                    p.Frente is Ponto frente ? new Ponto(mover(frente).X - mover(default).X,
                        mover(frente).Y - mover(default).Y, 0) : (Ponto?)null)).ToList();
                torre._vagas = _vagas.Select(v => (v.Pavimento, Mover(v.Regiao))).ToList();
                torre._areasSemShaft = _areasSemShaft.Select(a => (a.Pavimento, Mover(a.Regiao))).ToList();
                torre._areasSemTubo = _areasSemTubo.Select(Mover).ToList();
            });
        }

        /// <summary>O mesmo prédio, com os elementos e as peças lidos em outra ordem.</summary>
        internal PredioEmTorre Embaralhado(int semente) => Copia(torre =>
        {
            var sorteio = new Random(semente);
            torre._elementos = _elementos.OrderBy(_ => sorteio.Next()).ToList();
            torre._pecas = _pecas.OrderBy(_ => sorteio.Next()).ToList();
        });

        /// <summary>Do Tipo 3 até este pavimento, que é o último conferido. O esgoto sai no teto do pavimento sob ele ou, com
        /// <paramref name="noSolo"/>, no solo.</summary>
        internal CaminhoDaDescida Caminho(string ate = Terreo, bool noSolo = false)
        {
            int ultimo = Array.IndexOf(DeBaixoParaCima, ate), analisado = Array.IndexOf(DeBaixoParaCima, Tipo3);
            string daSaida = noSolo ? ate : DeBaixoParaCima[ultimo - 1];
            return new CaminhoDaDescida(DaDescida(Tipo3),
                DeBaixoParaCima.Skip(ultimo).Take(analisado - ultimo).Reverse().Select(DaDescida).ToList(),
                new SaidaDoEsgoto(daSaida, NivelMm(daSaida), noSolo), _areasSemTubo);
        }

        private PavimentoDaDescida DaDescida(string nome) => new PavimentoDaDescida(nome,
            new PavimentoLido(NivelMm(nome), NivelMm(nome) + PeDireitoMm, _elementos.Select(e => e.Elemento).ToList()),
            _areasSemShaft.Where(a => a.Pavimento == nome).Select(a => a.Regiao).ToList(),
            _vagas.Where(v => v.Pavimento == nome).Select(v => v.Regiao).ToList(),
            PecaLida.DoPavimento(_pecas, NivelMm(nome), NivelMm(nome) + PeDireitoMm));

        private static double NivelMm(string pavimento) => (Array.IndexOf(DeBaixoParaCima, pavimento) - 1) * PeDireitoMm;

        private static IEnumerable<(string, Prisma)> NoNivel(string pavimento, IEnumerable<Prisma> elementos) =>
            elementos.Select(e => (pavimento, new Prisma(e.Referencia, e.Categoria, e.Regiao, e.FundoMm + NivelMm(pavimento),
                e.TopoMm + NivelMm(pavimento))));

        private static string Referencia(CategoriaDoPrisma categoria, int id) => RegrasDaLeitura.Referencia(categoria, id.ToString(), 1,
            categoria is CategoriaDoPrisma.ParedeLeve or CategoriaDoPrisma.PortaOuJanela or CategoriaDoPrisma.Escada ? "ARQ" : "EST");

        private PredioEmTorre Copia(Action<PredioEmTorre> mudar)
        {
            var copia = (PredioEmTorre)MemberwiseClone();
            mudar(copia);
            return copia;
        }
    }
}
