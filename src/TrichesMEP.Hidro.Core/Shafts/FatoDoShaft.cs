using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta para o shaft existir, em ordem de atenção crescente.</summary>
    public enum ClasseDeShaft { Pronto, SoPedirOFuro, FaltaConferir, MudaProjetoDeOutro, SemSaida }

    /// <summary>O assunto de um fato, do que mais impede ao que menos pede: a ordem decide qual deles a lista mostra. A classe de cada um
    /// está em <see cref="FatoDoShaft.Regra"/>. Dentro de Muda projeto de outro, a estrutura vem antes da arquitetura, porque muda menos.</summary>
    internal enum MotivoDoFato
    {
        LugarReprovado, NaoDesce, CruzaComOutro, TubosSeCruzam, SemProposta, SemRotaAteAReserva, DesvioSemSaida,
        VigaNaSaida, PertoDaViga, BordaDaLaje, ForroBaixa, TuboNaArquitetura, ReservaNaArquitetura, EmCimaDePeca, SobreArmario,
        SoltoNoAmbiente, SemApoioEmbaixo,
        DescidaNaoConferida, ContinuaEmOutraReserva, TuboForaDaReserva, SemMontagem, MontagemComAviso, CurvaEmParede, ForroSuposto,
        FolgaCurta, QuedaDaRota, PrumadaNaPeca, TuboNoCaminho, PrumadaPendente, LajeSuposta, VazioGrande, SobrepoeSugerido, ReservaDeslocada, InseridoAConferir,
        LeituraDoLugar, AvisoDoLugar, TracadoInicial, LeituraIncompleta, LeituraPendente,
        LajeSemFuro, LajeNoMeio, PassagemEmParede, SobreParedeFina, ParedeNaDescida, PisoDaArquitetura,
        ConfirmarVao, AberturaExistente
    }

    /// <summary>Uma coisa que falta para o shaft existir: o que é, com a medida, a classe e quem resolve.</summary>
    internal sealed class FatoDoShaft : IEquatable<FatoDoShaft>
    {
        private const string Estrutura = "estrutura", Arquitetura = "arquitetura";

        /// <param name="acao">O que fazer. A lista mostra só o texto; o detalhe, os dois.</param>
        /// <param name="detalhe">As peças e os pavimentos, que só cabem nos detalhes.</param>
        /// <param name="andar">O pavimento que a leitura não trouxe inteiro.</param>
        internal FatoDoShaft(MotivoDoFato motivo, string texto, string acao = null, string detalhe = null, string andar = null)
        {
            Motivo = motivo; Texto = texto; Acao = acao; Detalhe = detalhe; Andar = andar;
            (Classe, Quem, DeTodos) = Regra(motivo);
        }

        internal MotivoDoFato Motivo { get; }
        internal ClasseDeShaft Classe { get; }
        /// <summary>De quem é o projeto que muda ou que dá a passagem. Nulo quando é do próprio projetista.</summary>
        internal string Quem { get; }
        /// <summary>Vale para quase todos os lugares do pavimento, e por isso não diz por onde começar.</summary>
        internal bool DeTodos { get; }
        internal string Texto { get; }
        internal string Acao { get; }
        internal string Detalhe { get; }
        internal string Andar { get; }

        internal static (ClasseDeShaft Classe, string Quem, bool DeTodos) Regra(MotivoDoFato motivo) => motivo switch
        {
            MotivoDoFato.LugarReprovado or MotivoDoFato.NaoDesce or MotivoDoFato.CruzaComOutro or MotivoDoFato.TubosSeCruzam or
                MotivoDoFato.SemProposta or MotivoDoFato.DesvioSemSaida or MotivoDoFato.SemRotaAteAReserva => (ClasseDeShaft.SemSaida, null, false),
            MotivoDoFato.VigaNaSaida or MotivoDoFato.PertoDaViga or MotivoDoFato.BordaDaLaje =>
                (ClasseDeShaft.MudaProjetoDeOutro, Estrutura, false),
            MotivoDoFato.ForroBaixa or MotivoDoFato.TuboNaArquitetura or MotivoDoFato.ReservaNaArquitetura or MotivoDoFato.EmCimaDePeca or
                MotivoDoFato.SobreArmario or MotivoDoFato.SoltoNoAmbiente or MotivoDoFato.SemApoioEmbaixo =>
                (ClasseDeShaft.MudaProjetoDeOutro, Arquitetura, false),
            MotivoDoFato.DescidaNaoConferida or MotivoDoFato.ContinuaEmOutraReserva or MotivoDoFato.TuboForaDaReserva or
                MotivoDoFato.SemMontagem or MotivoDoFato.MontagemComAviso or
                MotivoDoFato.CurvaEmParede or MotivoDoFato.ForroSuposto or MotivoDoFato.FolgaCurta or MotivoDoFato.QuedaDaRota or
                MotivoDoFato.PrumadaNaPeca or MotivoDoFato.TuboNoCaminho or MotivoDoFato.PrumadaPendente or MotivoDoFato.LajeSuposta or
                MotivoDoFato.VazioGrande or MotivoDoFato.SobrepoeSugerido or MotivoDoFato.ReservaDeslocada or MotivoDoFato.InseridoAConferir or
                MotivoDoFato.LeituraDoLugar or MotivoDoFato.AvisoDoLugar or MotivoDoFato.TracadoInicial => (ClasseDeShaft.FaltaConferir, null, false),
            MotivoDoFato.LeituraIncompleta or MotivoDoFato.LeituraPendente => (ClasseDeShaft.FaltaConferir, null, true),
            MotivoDoFato.LajeSemFuro => (ClasseDeShaft.SoPedirOFuro, Estrutura, true),
            MotivoDoFato.LajeNoMeio => (ClasseDeShaft.SoPedirOFuro, Estrutura, false),
            MotivoDoFato.PassagemEmParede or MotivoDoFato.SobreParedeFina or MotivoDoFato.ParedeNaDescida =>
                (ClasseDeShaft.SoPedirOFuro, Arquitetura, false),
            MotivoDoFato.PisoDaArquitetura => (ClasseDeShaft.SoPedirOFuro, Arquitetura, true),
            MotivoDoFato.ConfirmarVao => (ClasseDeShaft.Pronto, Arquitetura, true),
            MotivoDoFato.AberturaExistente => (ClasseDeShaft.Pronto, null, true),
            _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Diga a classe deste fato.")
        };

        /// <summary>O fato de cada aviso da descida. O que para a prumada não chega aqui: vira o desvio ou o lugar sem saída.</summary>
        internal static MotivoDoFato Do(MotivoDaDescida motivo) => motivo switch
        {
            MotivoDaDescida.PoucaFolga => MotivoDoFato.PertoDaViga,
            MotivoDaDescida.VigaNoSolo => MotivoDoFato.VigaNaSaida,
            MotivoDaDescida.ForaDaLaje => MotivoDoFato.BordaDaLaje,
            MotivoDaDescida.VidroDeBox or MotivoDaDescida.Bancada => MotivoDoFato.TuboNaArquitetura,
            MotivoDaDescida.DentroDaParede => MotivoDoFato.ParedeNaDescida,
            MotivoDaDescida.EstruturaNaoLida => MotivoDoFato.LeituraIncompleta,
            _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Diga a classe deste aviso da descida.")
        };

        /// <summary>O fato de cada situação da laje. Nulo na abertura, que é a passagem pronta.</summary>
        internal static MotivoDoFato? Da(LajeNoShaft laje) => laje switch
        {
            LajeNoShaft.NaoLida => MotivoDoFato.LeituraIncompleta,
            LajeNoShaft.Cheia => MotivoDoFato.LajeSemFuro,
            LajeNoShaft.ForaDaLaje => MotivoDoFato.BordaDaLaje,
            LajeNoShaft.VazioGrande => MotivoDoFato.VazioGrande,
            LajeNoShaft.Abertura => null,
            _ => throw new ArgumentOutOfRangeException(nameof(laje), laje, "Diga a classe desta laje.")
        };

        /// <summary>Do aviso que só tem o texto. O que a análise escreve leva o motivo.</summary>
        internal static IReadOnlyList<FatoDoShaft> DosTextos(IEnumerable<string> avisos) =>
            avisos.Select(a => new FatoDoShaft(MotivoDoFato.AvisoDoLugar, a)).ToList();

        public bool Equals(FatoDoShaft outro) => outro != null && Motivo == outro.Motivo && Texto == outro.Texto;
        public override bool Equals(object outro) => Equals(outro as FatoDoShaft);
        public override int GetHashCode() => Texto.GetHashCode();
    }
}
