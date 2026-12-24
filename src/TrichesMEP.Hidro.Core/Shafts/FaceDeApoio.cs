using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Face vertical de um apoio, vista em planta. O lado de fora fica à direita de quem vai do início ao fim.</summary>
    internal sealed class FaceDeApoio
    {
        private readonly string _apoio;
        private readonly int _indice;
        private readonly Ponto _inicio, _direcao, _paraFora;

        private FaceDeApoio(string apoio, int indice, Ponto inicio, Ponto fim)
        {
            _apoio = apoio; _indice = indice; _inicio = inicio;
            ComprimentoMm = Medida.Horizontal(inicio, fim);
            _direcao = Unitario(Vetor(inicio, fim)).Value;
            _paraFora = LocalDeShaft.Frente(_direcao);
        }

        internal double ComprimentoMm { get; }

        /// <summary>As faces do contorno externo do apoio.</summary>
        internal static IEnumerable<FaceDeApoio> De(Prisma apoio)
        {
            List<Ponto> cantos = Cantos(apoio.Regiao.Contorno);
            return cantos.Select((canto, i) => new FaceDeApoio(apoio.Referencia, i, canto, cantos[(i + 1) % cantos.Count]));
        }

        /// <summary>O contorno em sentido anti-horário, sem vértice repetido ou alinhado: nenhum deles divide um lado.</summary>
        internal static List<Ponto> Cantos(IReadOnlyList<Ponto> contorno)
        {
            // O vértice mais distante do primeiro é sempre um canto. A partir dele sai um vértice por vez, medido contra a
            // linha entre o último que ficou e o próximo: um arco de muitas cordas curtas perde lados, mas não some.
            int partida = Enumerable.Range(0, contorno.Count)
                .OrderByDescending(i => Medida.Horizontal(contorno[0], contorno[i])).First();
            var cantos = new List<Ponto> { contorno[partida] };
            for (int i = 1; i < contorno.Count; i++)
            {
                Ponto vertice = contorno[(partida + i) % contorno.Count], proximo = contorno[(partida + i + 1) % contorno.Count];
                if (Medida.Horizontal(vertice, Projetar(vertice, cantos[cantos.Count - 1], proximo)) > Tolerancia) cantos.Add(vertice);
            }
            double areaDupla = 0;
            for (int i = 1; i + 1 < cantos.Count; i++)
                areaDupla += Cross(Vetor(cantos[0], cantos[i]), Vetor(cantos[0], cantos[i + 1]));
            if (areaDupla < 0) cantos.Reverse();
            return cantos;
        }

        /// <summary>O local encostado por fora, com o centro a esta distância do início da face.</summary>
        internal LocalDeShaft Local(double centroNaFaceMm, DimensoesDoShaft dimensoes, bool doUsuario) =>
            new LocalDeShaft(Em(centroNaFaceMm, dimensoes.ProfundidadeMm / 2), _direcao, dimensoes, _apoio, _indice, doUsuario);

        /// <summary>Onde o clique cai em relação à face. A distância conta, na perpendicular, da borda do retângulo centrado
        /// no clique e, ao longo da face, do próprio clique: um shaft comprido clicado além da ponta não é puxado para ela.
        /// As duas distâncias vêm sem o ruído da conta, que não pode escolher a face.</summary>
        internal (double DistanciaMm, double AoPlanoMm, double AoLongoMm) Medir(Ponto clique, double profundidadeMm)
        {
            Ponto doInicio = Vetor(_inicio, clique);
            double aoLongoMm = Dot(doInicio, _direcao), aoPlanoMm = Math.Abs(Dot(doInicio, _paraFora));
            double alemDaPontaMm = Math.Max(0, Math.Max(-aoLongoMm, aoLongoMm - ComprimentoMm));
            double daBordaMm = Math.Max(0, aoPlanoMm - profundidadeMm / 2);
            return (Medida.SemRuido(Math.Sqrt(alemDaPontaMm * alemDaPontaMm + daBordaMm * daBordaMm)), Medida.SemRuido(aoPlanoMm),
                aoLongoMm);
        }

        /// <summary>De onde até onde, ao longo da face, a região ocupa a faixa do shaft. A região conta inteira, do primeiro ao
        /// último ponto na faixa. Nulo quando não entra nela.</summary>
        /// <param name="avancoMm">Quanto a região pode avançar sob o shaft sem impedir.</param>
        internal (double DeMm, double AteMm)? ExtensaoNaFaixa(RegiaoEmPlanta regiao, double profundidadeMm, double avancoMm)
        {
            // Os quatro limites da faixa. Ao longo da face, ela passa das pontas: a parede que encosta numa ponta entra. Na
            // profundidade, é o que Verificar conta como encostado: o retângulo recuado, com a tolerância de Sobrepoe.
            const double recuoMm = GeradorDeCandidatos.RecuoDeContatoMm;
            double inicioMm = -recuoMm, fimMm = ComprimentoMm + recuoMm;
            double frenteMm = recuoMm + avancoMm - Tolerancia, fundoMm = profundidadeMm - frenteMm;
            // São faces × impedimentos: a caixa envolvente da região recusa aqui quase todos.
            if (!regiao.Sobrepoe(new[] { Em(inicioMm, frenteMm), Em(fimMm, frenteMm), Em(fimMm, fundoMm), Em(inicioMm, fundoMm) }))
                return null;

            double deMm = double.PositiveInfinity, ateMm = double.NegativeInfinity;
            IReadOnlyList<Ponto> contorno = regiao.Contorno;
            for (int i = 0; i < contorno.Count; i++)
            {
                Ponto a = Vetor(_inicio, contorno[i]), b = Vetor(_inicio, contorno[(i + 1) % contorno.Count]);
                double aoLongoDeAMm = Dot(a, _direcao), aoLongoDoLadoMm = Dot(b, _direcao) - aoLongoDeAMm;
                double paraForaDeAMm = Dot(a, _paraFora), paraForaDoLadoMm = Dot(b, _paraFora) - paraForaDeAMm;
                // Frações do lado em que ele entra e sai da faixa, na profundidade.
                double entra = 0, sai = 1;
                if (Math.Abs(paraForaDoLadoMm) > Medida.Epsilon)
                {
                    double naFrente = (frenteMm - paraForaDeAMm) / paraForaDoLadoMm, noFundo = (fundoMm - paraForaDeAMm) / paraForaDoLadoMm;
                    entra = Math.Max(0, Math.Min(naFrente, noFundo)); sai = Math.Min(1, Math.Max(naFrente, noFundo));
                }
                else if (paraForaDeAMm < frenteMm || paraForaDeAMm > fundoMm) continue;
                if (entra > sai) continue;

                double umMm = aoLongoDeAMm + aoLongoDoLadoMm * entra, outroMm = aoLongoDeAMm + aoLongoDoLadoMm * sai;
                deMm = Math.Min(deMm, Math.Min(umMm, outroMm)); ateMm = Math.Max(ateMm, Math.Max(umMm, outroMm));
            }
            // O que passa das pontas da faixa cobre a ponta, mesmo sem lado nenhum ali.
            deMm = Math.Max(deMm, inicioMm); ateMm = Math.Min(ateMm, fimMm);
            return deMm <= ateMm ? (deMm, ateMm) : ((double, double)?)null;
        }

        private Ponto Em(double aoLongoMm, double paraForaMm) => Somar(Somar(_inicio, _direcao, aoLongoMm), _paraFora, paraForaMm);
    }
}
