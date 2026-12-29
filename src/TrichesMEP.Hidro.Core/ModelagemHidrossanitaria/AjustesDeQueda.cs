using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        // O desenho do projetista e, quando lhe falta queda, o que o próprio motor responde a cada ajuste de cota.
        private static (List<TrechoSanitario> Trechos, FaltaDeQueda Queda)? DesenhoConferido(IReadOnlyList<PecaSanitaria> pecas,
            PecaSanitaria[] saidas, Dictionary<PecaSanitaria, double> cargas, List<TrechoSanitario> entradas, DestinoSanitario d)
        {
            var desenho = DesenhoDoProjetista(saidas, cargas, entradas, d);
            if (!desenho.HasValue) return null;
            var (trechos, falta) = desenho.Value;
            if (falta <= 0) return (trechos, null);
            var comColetorBaixo = DesenhoDoProjetista(saidas, cargas, entradas, d.MaisBaixo(FaltaDeQueda.Arredondar(falta)));
            return (trechos, new FaltaDeQueda(d, falta,
                Fecha(comColetorBaixo) ? (comColetorBaixo.Value.Trechos, null)
                    : (null, "Baixar o coletor não resolve: o traçado não cabe com ele nessa cota."),
                ComCaixaMaisAlta(pecas, trechos, falta, d)));
        }

        private static bool Fecha((List<TrechoSanitario> Trechos, double FaltaMm)? desenho) => desenho?.FaltaMm <= 0;

        // A família inteira sobe, com a saída e as entradas: os ramais que chegam a ela perdem essa queda, e a junção sobe a falta.
        private static (List<TrechoSanitario> Trechos, string Ressalva) ComCaixaMaisAlta(IReadOnlyList<PecaSanitaria> pecas,
            List<TrechoSanitario> trechos, double falta, DestinoSanitario d)
        {
            const string naoResolve = "Subir a caixa não resolve: ", semRamal = naoResolve + "um ramal que chega a ela fica sem queda ou sem encaixe.";
            var novas = pecas.Select(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada ? MaisAlta(p, FaltaDeQueda.Arredondar(falta)) : p).ToArray();
            (IReadOnlyList<Ligacao> Ligacoes, Dictionary<PecaSanitaria, double> Cargas, List<TrechoSanitario> Ramais) rede;
            try { rede = Encaminhar(novas); }
            catch (ArgumentException) { return (null, semRamal); } // LigarEntradas recusa quando um aparelho obrigatório não chega à caixa.
            // Um lavatório sem vínculo físico não é recusado: ele sai da caixa e vira a terceira saída.
            var saidas = novas.Where(p => rede.Ligacoes.All(l => l.Fonte != p)).ToArray();
            if (saidas.Length != 2) return (null, semRamal);
            var desenho = DesenhoDoProjetista(saidas, rede.Cargas, rede.Ramais, d);
            if (Fecha(desenho)) return (desenho.Value.Trechos, null);
            var descida = trechos.First(t => t.PecaId == saidas.First(p => p.Tipo == TipoPecaSanitaria.Bacia).Id);
            double sobra = descida.InicioMm.Z - descida.FimMm.Z - falta;
            return (null, naoResolve + (sobra < QuedaDaBaciaMm
                ? $"a bacia ficaria com {FaltaDeQueda.ParaBaixo(sobra)} mm de descida, e o mínimo é {QuedaDaBaciaMm:0} mm."
                : "o traçado não cabe com ela nessa cota."));
        }

        private static PecaSanitaria MaisAlta(PecaSanitaria p, double mm) =>
            new PosicaoPecaImplantacao(new GeometriaPecaImplantacao(p.Id, p.Tipo, p.SaidaMm),
                new Ponto(p.SaidaMm.X, p.SaidaMm.Y, p.SaidaMm.Z + mm), 0).NaPosicaoProposta(p);

        // Os ramais que chegam às caixas e a carga de cada peça, já com o que ela recebe.
        private static (IReadOnlyList<Ligacao> Ligacoes, Dictionary<PecaSanitaria, double> Cargas, List<TrechoSanitario> Ramais) Encaminhar(
            IReadOnlyList<PecaSanitaria> pecas)
        {
            var ligacoes = LigarEntradas(pecas);
            var cargas = pecas.ToDictionary(p => p, Carga);
            foreach (var ligacao in ligacoes) cargas[ligacao.Caixa] += cargas[ligacao.Fonte];
            return (ligacoes, cargas, ligacoes.SelectMany(l => l.Trechos).ToList());
        }
    }
}
