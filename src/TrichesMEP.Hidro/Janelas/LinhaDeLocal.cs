using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Um local na tela. As propriedades públicas são as que as tabelas leem: número fica número, para ordenar, e o
    /// reprovado, que não tem rota, não tem nenhum.</summary>
    internal sealed class LinhaDeLocal : INotifyPropertyChanged
    {
        private readonly ResultadoDaAnalise _resultado;
        private bool _marcado;

        internal LinhaDeLocal(LocalAnalisado local, int ordem, ResultadoDaAnalise resultado)
        {
            Local = local;
            Ordem = ordem;
            _resultado = resultado;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        internal LocalAnalisado Local { get; }
        /// <summary>O lugar na ordem da análise.</summary>
        internal int Ordem { get; }

        public string Nome => Local.Lugar?.Nome ?? TextoDeShafts.DoLocal(Local.Local);
        public bool SegundaLinha => Local.Lugar?.SegundaLinha == true;
        /// <summary>A que já tem shaft próprio aparece sempre.</summary>
        internal bool Recolhida => Local.Lugar?.PertoDe != null && Local.Verificacao.JaInserido == null;
        /// <summary>A que Marcar todos marca: uma por aparelho. O ponto do usuário é outra posição para comparar.</summary>
        internal bool Principal => PodeMarcar && Local.Lugar != null && !SegundaLinha && !Recolhida && !Local.Local.DoUsuario;
        public string Dica => Local.Lugar?.PertoDe != null ? "perto de " + Local.Lugar.PertoDe : null;
        public double? DistanciaM => Local.Lugar?.DistanciaMm / 1000;
        public double? RotaM => Local.ComprimentoMm / 1000;
        public int? Vigas => Local.Viavel ? Local.Vigas.Count : (int?)null;
        public int? Paredes => Local.Viavel ? Local.Travessias.Count : (int?)null;
        public double? SobraCm => TextoDeShafts.SobraInteiraMm(Local) / 10;
        /// <summary>Nulo sem descida, como o motivo dele.</summary>
        public string RetoAte => Local.Descida == null ? null : TextoDaDescida.Valor(Local.Descida) +
            (Local.Lugar != null && !_resultado.Conferido ? "\nnão conferido" : "");
        public string MotivoDoRetoAte => Local.Descida == null ? null : TextoDaDescida.Motivo(Local.Descida,
            Local.Lugar == null ? null : Local.Avisos.FirstOrDefault());
        public string Situacao => TextoDeShafts.DaSituacao(Local, _resultado.Conferido);
        public Brush CorDoMotivo => _resultado.Classificacao(Local) is ClassificacaoDeShaft classe
            ? IndicadorDeShaft.Cor(classe.Classe) : SystemColors.WindowTextBrush;
        public string Motivo => Local.Lugar == null ? TextoDeShafts.DoMotivo(Local) : TextoDaDescida.MotivoNaLista(Local, _resultado);
        public string NomeDaCaixa => "Marcar " + TextoDeShafts.DoLocal(Local);
        /// <summary>A linha inteira: é daqui que o leitor de tela tira o nome dela.</summary>
        public override string ToString()
        {
            if (Local.Lugar == null) return $"{Nome}   {TextoDeShafts.DaLinha(Local)}" +
                (Local.Descida == null ? "" : "   " + TextoDaDescida.Observacao(Local.Descida));
            string distancia = DistanciaM.HasValue ? TextoTracadoRamal.Numero(DistanciaM.Value, "0.00") + " m" : null;
            return string.Join("   ", new[] { TextoDeShafts.DoLocal(Local), distancia, RetoAte, Motivo, Dica }.Where(t => t != null));
        }

        /// <summary>O que pede forro mais baixo é viável, e quem decide é o usuário.</summary>
        public bool PodeMarcar => Local.Viavel && Local.Verificacao.JaInserido == null &&
            (Local.Lugar == null || Local.Descida?.Situacao != SituacaoDaDescida.NaoDesce);
        public bool Marcado
        {
            get => _marcado;
            set
            {
                _marcado = value && PodeMarcar;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Marcado)));
            }
        }
    }
}
