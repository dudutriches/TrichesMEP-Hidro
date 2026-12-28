using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Do que o modelo entrega às regiões em planta da análise: os laços de uma face, o retângulo de um elemento e o vão
    /// da porta na parede.</summary>
    public static class ContornosEmPlanta
    {
        // Mais curta que isto, a aresta não diz para onde o elemento está virado.
        private const double ArestaMinimaMm = 50;

        /// <summary>Os laços de uma face só: os de duas faces, como a de cima e a de baixo da laje, se anulam. Laço dentro de
        /// outro é furo dele, e laço dentro do furo é outra região, em qualquer ordem e sentido. O laço sem área, que o Revit
        /// também entrega, sai: um furo assim derrubaria a laje inteira.</summary>
        public static IReadOnlyList<RegiaoEmPlanta> Separar(IEnumerable<IReadOnlyList<Ponto>> lacos)
        {
            var externos = new List<(RegiaoEmPlanta Contorno, List<RegiaoEmPlanta> Furos)>();
            // Do maior ao menor, quem envolve um laço já entrou, e o último que o envolve é o mais próximo. Quem decide é o laço
            // inteiro, e não as cordas: elas cortam por dentro da curva e deixariam de fora um furo rente a ela.
            foreach (RegiaoEmPlanta laco in lacos.Where(Valido).OrderByDescending(AreaMm2).Select(l => new RegiaoEmPlanta(l)))
            {
                var dono = externos.FindLast(e => Envolve(e.Contorno, laco));
                if (dono.Contorno == null || dono.Furos.Any(furo => Envolve(furo, laco)))
                    externos.Add((laco, new List<RegiaoEmPlanta>()));
                else dono.Furos.Add(laco);
            }
            return externos.Select(e => (Contorno: ContornoEmCordas.De(e.Contorno.Contorno),
                    Furos: e.Furos.Select(furo => ContornoEmCordas.De(furo.Contorno)).Where(Valido).ToList()))
                .Where(e => Valido(e.Contorno)).Select(e => new RegiaoEmPlanta(e.Contorno, e.Furos)).ToList().AsReadOnly();
        }

        /// <summary>O de menor área entre os retângulos paralelos a uma aresta de 50 mm ou mais que envolvem todas as partes, com
        /// as bordas recuadas. Nulo quando não sobra nada depois do recuo.</summary>
        public static RegiaoEmPlanta MenorRetangulo(IEnumerable<IReadOnlyList<Ponto>> partes, double recuoMm = 0)
        {
            List<IReadOnlyList<Ponto>> todas = partes.ToList();
            List<Ponto> envoltoria = Envoltoria(todas.SelectMany(parte => parte));
            // Na peça redonda e pequena, nenhuma aresta chega a 50 mm: vale o eixo X.
            var (direcao, aoLongo, atravessado) = todas.SelectMany(DirecoesDasArestas).DefaultIfEmpty(new Ponto(1, 0, 0))
                .Select(d => (d, AoLongo: Extensao(envoltoria, d), Atravessado: Extensao(envoltoria, Perpendicular(d))))
                .OrderBy(r => Medida.SemRuido(TamanhoMm(r.AoLongo) * TamanhoMm(r.Atravessado))).First();
            return Retangulo(direcao, (aoLongo.DeMm + recuoMm, aoLongo.AteMm - recuoMm),
                (atravessado.DeMm + recuoMm, atravessado.AteMm - recuoMm));
        }

        /// <summary>O vão da porta ou janela na parede que pega mais do elemento, na soma das partes. Sem parede, como na porta
        /// da parede cortina, o menor retângulo do elemento.</summary>
        /// <param name="partes">A envoltória em planta de cada sólido do elemento.</param>
        /// <param name="paredes">As paredes na altura do elemento.</param>
        public static RegiaoEmPlanta Vao(IReadOnlyList<IReadOnlyList<Ponto>> partes, IEnumerable<RegiaoEmPlanta> paredes)
        {
            var naParede = paredes.SelectMany(parede => VaoNaParede.Medir(partes, parede)).Where(vao => vao.Regiao != null)
                .OrderByDescending(vao => Medida.SemRuido(vao.SomaDasPartesMm)).FirstOrDefault();
            return naParede.Regiao ?? MenorRetangulo(partes);
        }

        private static bool Envolve(RegiaoEmPlanta fora, RegiaoEmPlanta laco) =>
            laco.Contorno.All(ponto => fora.Cobre(ponto, Tolerancia));

        internal static double AreaMm2(IReadOnlyList<Ponto> laco) => Math.Abs(AreaComSinalMm2(laco));

        /// <summary>Negativa em sentido horário.</summary>
        internal static double AreaComSinalMm2(IReadOnlyList<Ponto> laco)
        {
            double areaDupla = 0;
            for (int i = 1; i + 1 < laco.Count; i++)
                areaDupla += Cross(Vetor(laco[0], laco[i]), Vetor(laco[0], laco[i + 1]));
            return areaDupla / 2;
        }

        /// <summary>Os cantos do menor contorno convexo em volta dos pontos. Só eles decidem o retângulo, e a vaga que traz o
        /// carro tem milhares de pontos e de arestas.</summary>
        internal static List<Ponto> Envoltoria(IEnumerable<Ponto> pontos)
        {
            var vistos = new HashSet<(double X, double Y)>();
            var ordenados = pontos.Where(p => vistos.Add((p.X, p.Y))).OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            if (ordenados.Count < 2) return ordenados;
            var cantos = new List<Ponto>();
            // Na ida, o lado de baixo; na volta, o de cima.
            foreach (IEnumerable<Ponto> sentido in new[] { ordenados, Enumerable.Reverse(ordenados) })
            {
                int antesDoLado = cantos.Count;
                // Sem virar à esquerda no último, ele não é canto.
                bool ViraNoUltimo(Ponto proximo) => Cross(Vetor(cantos[cantos.Count - 2], cantos[cantos.Count - 1]),
                    Vetor(cantos[cantos.Count - 1], proximo)) > 0;
                foreach (Ponto ponto in sentido)
                {
                    while (cantos.Count >= antesDoLado + 2 && !ViraNoUltimo(ponto)) cantos.RemoveAt(cantos.Count - 1);
                    cantos.Add(ponto);
                }
                cantos.RemoveAt(cantos.Count - 1);
            }
            return cantos;
        }

        private static IEnumerable<Ponto> DirecoesDasArestas(IReadOnlyList<Ponto> parte) => parte
            .Select((ponto, i) => (De: ponto, Ate: parte[(i + 1) % parte.Count]))
            .Where(aresta => Medida.SemRuido(Medida.Horizontal(aresta.De, aresta.Ate)) >= ArestaMinimaMm)
            .Select(aresta => Unitario(Vetor(aresta.De, aresta.Ate)).Value);

        internal static Ponto Perpendicular(Ponto direcao) => new Ponto(-direcao.Y, direcao.X, 0);

        internal static double TamanhoMm((double DeMm, double AteMm) extensao) => extensao.AteMm - extensao.DeMm;

        /// <summary>De onde até onde os pontos vão na direção, a partir da origem. Sem pontos, sai invertida.</summary>
        internal static (double DeMm, double AteMm) Extensao(IReadOnlyList<Ponto> pontos, Ponto direcao)
        {
            double deMm = double.PositiveInfinity, ateMm = double.NegativeInfinity;
            foreach (Ponto ponto in pontos)
            {
                double posicaoMm = Dot(ponto, direcao);
                deMm = Math.Min(deMm, posicaoMm); ateMm = Math.Max(ateMm, posicaoMm);
            }
            return (deMm, ateMm);
        }

        /// <summary>Nulo quando não tem área. A conta da área não basta: com as duas extensões invertidas pelo recuo, ela volta a
        /// dar positiva.</summary>
        internal static RegiaoEmPlanta Retangulo(Ponto direcao, (double DeMm, double AteMm) aoLongo,
            (double DeMm, double AteMm) atravessado)
        {
            Ponto perpendicular = Perpendicular(direcao);
            Ponto Canto(double aoLongoMm, double atravessadoMm) =>
                Somar(Somar(new Ponto(0, 0, 0), direcao, aoLongoMm), perpendicular, atravessadoMm);
            Ponto[] cantos =
            {
                Canto(aoLongo.DeMm, atravessado.DeMm), Canto(aoLongo.AteMm, atravessado.DeMm),
                Canto(aoLongo.AteMm, atravessado.AteMm), Canto(aoLongo.DeMm, atravessado.AteMm),
            };
            return TamanhoMm(aoLongo) > 0 && TamanhoMm(atravessado) > 0 && Valido(cantos) ? new RegiaoEmPlanta(cantos) : null;
        }
    }
}
