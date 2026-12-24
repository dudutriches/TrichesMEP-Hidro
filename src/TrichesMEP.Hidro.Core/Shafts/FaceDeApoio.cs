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
            List<Ponto> distintos = contorno.Where((p, i) =>
                Medida.Horizontal(p, contorno[(i + contorno.Count - 1) % contorno.Count]) > Tolerancia).ToList();
            List<Ponto> cantos = distintos.Where((p, i) => Medida.Horizontal(p, Projetar(p,
                distintos[(i + distintos.Count - 1) % distintos.Count], distintos[(i + 1) % distintos.Count])) > Tolerancia).ToList();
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
        /// no clique e, ao longo da face, do próprio clique: um shaft comprido clicado além da ponta não é puxado para ela.</summary>
        internal (double DistanciaMm, double AoPlanoMm, double AoLongoMm) Medir(Ponto clique, double profundidadeMm)
        {
            Ponto doInicio = Vetor(_inicio, clique);
            double aoLongoMm = Dot(doInicio, _direcao), aoPlanoMm = Math.Abs(Dot(doInicio, _paraFora));
            double alemDaPontaMm = Math.Max(0, Math.Max(-aoLongoMm, aoLongoMm - ComprimentoMm));
            double daBordaMm = Math.Max(0, aoPlanoMm - profundidadeMm / 2);
            return (Math.Sqrt(alemDaPontaMm * alemDaPontaMm + daBordaMm * daBordaMm), aoPlanoMm, aoLongoMm);
        }

        /// <summary>De onde até onde, ao longo da face, a região ocupa a faixa do shaft: a frente da face na profundidade
        /// dele, com o recuo da conferência. A região conta inteira, do primeiro ao último ponto na faixa. Nulo quando não
        /// entra nela.</summary>
        internal (double DeMm, double AteMm)? ExtensaoNaFaixa(RegiaoEmPlanta regiao, double profundidadeMm, double recuoMm)
        {
            double fimMm = ComprimentoMm - recuoMm, fundoMm = profundidadeMm - recuoMm;
            Ponto[] faixa = { Em(recuoMm, recuoMm), Em(fimMm, recuoMm), Em(fimMm, fundoMm), Em(recuoMm, fundoMm) };
            // São faces × impedimentos: a caixa envolvente da região recusa aqui quase todos.
            if (!regiao.Sobrepoe(faixa)) return null;

            double deMm = double.PositiveInfinity, ateMm = double.NegativeInfinity;
            // Sem lado da região por perto, a ponta da faixa ainda pode estar coberta por ela.
            if (regiao.ContemNoContorno(faixa[0]) || regiao.ContemNoContorno(faixa[3])) deMm = ateMm = recuoMm;
            if (regiao.ContemNoContorno(faixa[1]) || regiao.ContemNoContorno(faixa[2])) { deMm = Math.Min(deMm, fimMm); ateMm = fimMm; }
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
                    double noRecuo = (recuoMm - paraForaDeAMm) / paraForaDoLadoMm, noFundo = (fundoMm - paraForaDeAMm) / paraForaDoLadoMm;
                    entra = Math.Max(0, Math.Min(noRecuo, noFundo)); sai = Math.Min(1, Math.Max(noRecuo, noFundo));
                }
                else if (paraForaDeAMm < recuoMm || paraForaDeAMm > fundoMm) continue;
                if (entra > sai) continue;

                double umMm = aoLongoDeAMm + aoLongoDoLadoMm * entra, outroMm = aoLongoDeAMm + aoLongoDoLadoMm * sai;
                double doLadoMm = Math.Max(recuoMm, Math.Min(umMm, outroMm)), ateOLadoMm = Math.Min(fimMm, Math.Max(umMm, outroMm));
                if (doLadoMm > ateOLadoMm) continue;
                deMm = Math.Min(deMm, doLadoMm); ateMm = Math.Max(ateMm, ateOLadoMm);
            }
            return deMm <= ateMm ? (deMm, ateMm) : ((double, double)?)null;
        }

        private Ponto Em(double aoLongoMm, double paraForaMm) => Somar(Somar(_inicio, _direcao, aoLongoMm), _paraFora, paraForaMm);
    }
}
