using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>A queda que falta até a boca e os ajustes de cota que a resolvem. Um ajuste só é oferecido depois que o motor refaz o
    /// desenho com a cota nova, no valor que a tela mostra. O que só o modelo diz fica em <see cref="AConfirmar"/>.</summary>
    public sealed class FaltaDeQueda
    {
        // O desenho que o motor refez com o ajuste ou a frase que diz por que ele não é oferecido.
        private readonly (List<TrechoSanitario> Trechos, string Ressalva) _coletor, _caixa;

        internal FaltaDeQueda(DestinoSanitario destino, double faltaMm, (List<TrechoSanitario> Trechos, string Ressalva) coletorMaisBaixo,
            (List<TrechoSanitario> Trechos, string Ressalva) caixaMaisAlta)
        {
            Destino = destino; FaltaMm = faltaMm; AjusteMm = Arredondar(faltaMm);
            _coletor = coletorMaisBaixo; _caixa = caixaMaisAlta;
        }

        public DestinoSanitario Destino { get; }
        public double FaltaMm { get; }
        /// <summary>A falta arredondada para cima a 0,1 mm: o valor da tela, que é também o da conferência.</summary>
        public double AjusteMm { get; }
        public bool BaixarColetorResolve => _coletor.Ressalva == null;
        public bool SubirCaixaResolve => _caixa.Ressalva == null;

        public string Aviso
        {
            get
            {
                var ofertas = SemNulos(BaixarColetorResolve ? "a linha do coletor baixar" : null, SubirCaixaResolve ? "a caixa sifonada subir" : null);
                return string.Join(" ", SemNulos($"Faltam {ParaCima(FaltaMm)} mm de queda até a boca do coletor.",
                    ofertas.Length == 0 ? null : $"O traçado fecha se {string.Join(" ou se ", ofertas)} nessa medida.",
                    _coletor.Ressalva, _caixa.Ressalva));
            }
        }

        /// <summary>O aviso com a folga até a viga mais próxima, medida na montagem do Revit; nula quando a conferência das vigas ficou
        /// parcial. A rede sobe com a caixa: sem folga para a medida inteira, subir a caixa não é oferecido.</summary>
        public string AvisoComFolgaDeViga(double? folgaMm) => ComFolgaDeViga(folgaMm).Aviso;

        // A mesma falta, sem a oferta de subir a caixa quando a folga até a viga não cobre a medida inteira.
        internal FaltaDeQueda ComFolgaDeViga(double? folgaMm)
        {
            if (!SubirCaixaResolve || folgaMm >= AjusteMm) return this;
            string motivo = folgaMm.HasValue ? $"a viga mais próxima está a {ParaBaixo(folgaMm.Value)} mm do traçado" : "a folga até as vigas não foi conferida";
            return new FaltaDeQueda(Destino, FaltaMm, _coletor, NaoConfirmado("Subir a caixa", motivo));
        }

        /// <summary>O que o cálculo não vê e pede conferência no modelo antes do ajuste; nulo quando nenhum ajuste resolve.</summary>
        public string AConfirmar => !BaixarColetorResolve && !SubirCaixaResolve ? null : string.Join(" ", SemNulos(
            "O ajuste de cota foi conferido só no cálculo do traçado.",
            BaixarColetorResolve ? "Coletor: baixe a linha inteira, com as ligações dela, e confira forro e vigas. Baixar só a boca tira declividade do tubo." : null,
            SubirCaixaResolve ? "Caixa: a rede sobe junto. Confira a grelha no piso acabado, a laje e as vigas." : null));

        internal string[] Pendencias => SemNulos(Aviso, AConfirmar);

        // Deixa de oferecer o ajuste cujo desenho refeito não guarda as ligações à coluna de ventilação.
        internal FaltaDeQueda ConferirVentilacao(Func<List<TrechoSanitario>, bool> guardaAsLigacoes)
        {
            (List<TrechoSanitario>, string) Conferir((List<TrechoSanitario> Trechos, string Ressalva) ajuste, string nome) =>
                ajuste.Ressalva != null || guardaAsLigacoes(ajuste.Trechos) ? ajuste
                    : NaoConfirmado(nome, "a ventilação perde a ligação com a coluna");
            return new FaltaDeQueda(Destino, FaltaMm, Conferir(_coletor, "Baixar o coletor"), Conferir(_caixa, "Subir a caixa"));
        }

        // Com outras redes na seleção, o desenho refeito precisa conviver com elas. Ele segue com elas para a conferência da ventilação.
        internal FaltaDeQueda ComAsOutrasRedes(Func<List<TrechoSanitario>, List<TrechoSanitario>> reunir)
        {
            (List<TrechoSanitario>, string) Conferir((List<TrechoSanitario> Trechos, string Ressalva) ajuste, string nome)
            {
                if (ajuste.Ressalva != null) return ajuste;
                var rede = reunir(ajuste.Trechos);
                return (rede, rede == null ? $"{nome} não resolve: as outras redes da seleção interferem no traçado." : null);
            }
            return new FaltaDeQueda(Destino, FaltaMm, Conferir(_coletor, "Baixar o coletor"), Conferir(_caixa, "Subir a caixa"));
        }

        internal static double Arredondar(double faltaMm) => Math.Ceiling(faltaMm * 10 - 1e-6) / 10;

        internal static string ParaCima(double faltaMm) => Numero(Arredondar(faltaMm));

        // Uma medida que não chega ao mínimo não pode aparecer como se chegasse.
        internal static string ParaBaixo(double mm) => Numero(Math.Floor(mm * 10 + 1e-6) / 10);

        private static string Numero(double mm) => TextoTracadoRamal.Numero(mm, "0.0");

        private static (List<TrechoSanitario>, string) NaoConfirmado(string ajuste, string motivo) => (null, $"{ajuste} não está confirmado: {motivo}.");

        private static string[] SemNulos(params string[] frases) => frases.Where(f => f != null).ToArray();
    }
}
