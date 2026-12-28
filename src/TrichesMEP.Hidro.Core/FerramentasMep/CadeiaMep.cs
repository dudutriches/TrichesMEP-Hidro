using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    public sealed class ElementoMep
    {
        public ElementoMep(int id, IReadOnlyList<ConectorMep> conectores)
        {
            Id = id; Conectores = conectores;
        }

        public int Id { get; }
        public IReadOnlyList<ConectorMep> Conectores { get; }
    }

    public sealed class PassoDaCadeia
    {
        public PassoDaCadeia(int idElemento, int idElementoFixo, ParDeConectores par, Rotacao rotacao, Ponto translacaoMm)
        {
            IdElemento = idElemento; IdElementoFixo = idElementoFixo; Par = par; Rotacao = rotacao; TranslacaoMm = translacaoMm;
        }

        public int IdElemento { get; }
        /// <summary>Dono de Par.Fixo: o Id do conector só é único dentro do próprio elemento.</summary>
        public int IdElementoFixo { get; }
        /// <summary>Par na posição simulada da cadeia até este passo, antes do giro e da translação do elemento.</summary>
        public ParDeConectores Par { get; }
        /// <summary>Nula na cadeia sem alinhamento; aplicada antes da translação.</summary>
        public Rotacao Rotacao { get; }
        public Ponto TranslacaoMm { get; }
    }

    public static class CadeiaMep
    {
        /// <summary>Liga os elementos um a um ao fixo: a cada passo, o solto de par válido mais perto de um conector livre da cadeia.
        /// Sem alinhar, o par exige sentidos opostos. Para quando nenhum solto tem par válido.</summary>
        public static IReadOnlyList<PassoDaCadeia> Planejar(ElementoMep fixo, IReadOnlyList<ElementoMep> outros,
            double toleranciaGraus, bool alinhar) => Planejar(new[] { fixo }, outros, toleranciaGraus, alinhar);

        /// <summary>Como o de um fixo só, com vários elementos que não se movem: o fixo e os que já estão ligados a ele.</summary>
        public static IReadOnlyList<PassoDaCadeia> Planejar(IReadOnlyList<ElementoMep> fixos, IReadOnlyList<ElementoMep> outros,
            double toleranciaGraus, bool alinhar) =>
            Planejar(fixos, outros.Select(e => (IReadOnlyList<ElementoMep>)new[] { e }).ToList(), toleranciaGraus, alinhar);

        /// <summary>Como o anterior, tratando cada subconjunto já pré-ligado como um único corpo rígido móvel.</summary>
        public static IReadOnlyList<PassoDaCadeia> Planejar(IReadOnlyList<ElementoMep> fixos,
            IReadOnlyList<IReadOnlyList<ElementoMep>> grupos, double toleranciaGraus, bool alinhar)
        {
            var cadeia = fixos.SelectMany(f => f.Conectores.Select(c => (Dono: f.Id, Conector: c))).ToList();
            var soltos = grupos.Where(g => g != null && g.Count > 0).ToList();
            var passos = new List<PassoDaCadeia>();
            while (soltos.Count > 0)
            {
                var conectores = cadeia.Select(p => p.Conector).ToList();
                IReadOnlyList<ElementoMep> grupoEscolhido = null;
                ElementoMep escolhido = null;
                ParDeConectores melhor = null;
                foreach (var grupo in soltos)
                foreach (var el in grupo)
                {
                    var par = EscolhaDePar.Escolher(conectores, el.Conectores, toleranciaGraus, exigirOpostos: !alinhar).Par;
                    if (par != null && (melhor == null || par.DistanciaMm < melhor.DistanciaMm))
                    {
                        melhor = par;
                        escolhido = el;
                        grupoEscolhido = grupo;
                    }
                }
                if (melhor == null) break;

                var rotacao = alinhar ? MovimentoMep.ParaOpor(melhor) : null;
                var translacao = MovimentoMep.Translacao(melhor);
                int indiceFixo = conectores.IndexOf(melhor.Fixo);
                int donoFixo = cadeia[indiceFixo].Dono;
                passos.Add(new PassoDaCadeia(escolhido.Id, donoFixo, melhor, rotacao, translacao));

                cadeia[indiceFixo] = (donoFixo, Ligado(melhor.Fixo));
                foreach (var m in grupoEscolhido)
                foreach (var c in m.Conectores)
                {
                    var origem = rotacao?.AplicarEmPonto(c.OrigemMm) ?? c.OrigemMm;
                    var direcao = rotacao == null ? c.Direcao : Vetor.Girar(c.Direcao, rotacao.Eixo, rotacao.Radianos);
                    cadeia.Add((m.Id, new ConectorMep(c.Id, Vetor.Somar(origem, translacao), direcao, c.DnMm,
                        c.Ligado || (m == escolhido && c == melhor.Movel), c.Dominio, c.Forma)));
                }
                soltos.Remove(grupoEscolhido);
            }
            return passos;
        }

        private static ConectorMep Ligado(ConectorMep c) => new ConectorMep(c.Id, c.OrigemMm, c.Direcao, c.DnMm, true, c.Dominio, c.Forma);
    }
}
