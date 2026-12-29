using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.Shafts.ContornosEmPlanta;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que o tubo encontra na laje de piso de um pavimento, do que mais pede ao que menos pede. Cheia é a bolsa sobre alguma
    /// peça. Fora da laje é o lado aberto: a borda ou um vazio grande entre as peças. Vazio grande é o furo maior que um shaft, como o de
    /// escada. Abertura é a passagem do tamanho de um shaft, num furo da peça ou cercada por lajes e vigas.</summary>
    public enum LajeNoShaft { NaoLida, Cheia, ForaDaLaje, VazioGrande, Abertura }

    /// <summary>Os vãos sem laje nem viga de um pavimento. O lugar do shaft, o tubo que desce e o desvio fazem a mesma pergunta.</summary>
    internal sealed class VaoNaLaje
    {
        // shortcut: malha de 50 mm, que erra até isso em cada medida do vão e fecha o rasgo de menos de 100 mm; medir nos contornos
        // quando um caso real cair nessa faixa. O pátio cortado por vigas conta vão por vão: juntá-los exige saber qual viga é da borda.
        private const double PassoMm = 50;
        /// <summary>De cada peça: a emenda de até 50 mm entre painéis não abre o contorno.</summary>
        internal const double EmendaMm = 25;

        private readonly IndiceEmPlanta<Prisma> _cobertura;
        private readonly Ponto _origem, _direcao;
        // Uma resposta por vão, guardada em cada nó dele. A grade de rotas pergunta ao mesmo tempo por várias células.
        private readonly ConcurrentDictionary<(long, long), bool> _cabe = new ConcurrentDictionary<(long, long), bool>();

        internal VaoNaLaje(IReadOnlyList<Prisma> cobertura, IndiceEmPlanta<Prisma> indice)
        {
            _cobertura = indice;
            // Os eixos são os do maior lado das peças: no prédio girado, cada nó cai no mesmo lugar dele.
            var (de, ate) = cobertura.SelectMany(e => e.Regiao.Lados)
                .OrderByDescending(lado => Medida.SemRuido(Medida.Horizontal(lado.De, lado.Ate))).FirstOrDefault();
            _origem = de;
            _direcao = Unitario(Vetor(de, ate)) ?? new Ponto(1, 0, 0);
        }

        /// <summary>O ponto, que não está sobre peça nenhuma, fica num vão cercado e com as medidas de um vão de shaft.</summary>
        internal bool Contem(Ponto ponto)
        {
            Ponto daOrigem = Vetor(_origem, ponto);
            long coluna = (long)Math.Floor(Dot(daOrigem, _direcao) / PassoMm), linha = (long)Math.Floor(Cross(_direcao, daOrigem) / PassoMm);
            foreach (var no in new[] { (coluna, linha), (coluna + 1, linha), (coluna, linha + 1), (coluna + 1, linha + 1) })
                if (Livre(no)) return _cabe.TryGetValue(no, out bool cabe) ? cabe : Percorrer(no);
            return true; // mais estreito que a malha, está fechado
        }

        private Ponto Em((long Coluna, long Linha) no) =>
            Somar(Somar(_origem, _direcao, no.Coluna * PassoMm), Perpendicular(_direcao), no.Linha * PassoMm);

        private bool Livre((long, long) no)
        {
            Ponto ponto = Em(no);
            return !_cobertura.PertoDe(ponto).Any(e => e.Regiao.Cobre(ponto, EmendaMm));
        }

        /// <summary>Percorre o vão até fechar ou passar da área dele.</summary>
        private bool Percorrer((long Coluna, long Linha) inicio)
        {
            var vistos = new HashSet<(long, long)> { inicio };
            var vao = new List<(long Coluna, long Linha)> { inicio };
            bool cabe = true;
            for (int i = 0; cabe && i < vao.Count; i++)
                // Na diagonal também: girada, a passagem estreita só liga os nós por ela.
                for (int lado = 0; lado < 9; lado++)
                {
                    var vizinho = (vao[i].Coluna + lado % 3 - 1, vao[i].Linha + lado / 3 - 1);
                    if (!vistos.Add(vizinho) || !Livre(vizinho)) continue;
                    vao.Add(vizinho);
                    cabe &= vao.Count * PassoMm * PassoMm <= MedidaDoVao.AreaMaximaMm2 && (!_cabe.TryGetValue(vizinho, out bool outro) || outro);
                }
            cabe = cabe && TemMedidaDeShaft(vao);
            foreach (var no in vao) _cabe[no] = cabe;
            return cabe;
        }

        private bool TemMedidaDeShaft(List<(long, long)> vao)
        {
            // A borda fica entre o último nó livre, com a emenda, e um passo adiante: em média, meio passo de cada lado.
            IReadOnlyList<Ponto> retangulo = MenorRetangulo(new[] { Envoltoria(vao.Select(Em)) }, -PassoMm / 2 - EmendaMm).Contorno;
            double larguraMm = Medida.Horizontal(retangulo[0], retangulo[1]), alturaMm = Medida.Horizontal(retangulo[1], retangulo[2]);
            // O vão em L tem menos área que o retângulo em volta dele e o mesmo contorno.
            double areaMm2 = vao.Count * PassoMm * PassoMm + 2 * EmendaMm * (larguraMm + alturaMm) - 4 * EmendaMm * EmendaMm;
            return Medida.SemRuido(Math.Max(larguraMm, alturaMm)) <= MedidaDoVao.LadoMaximoMm &&
                Medida.SemRuido(areaMm2) <= MedidaDoVao.AreaMaximaMm2;
        }
    }
}
