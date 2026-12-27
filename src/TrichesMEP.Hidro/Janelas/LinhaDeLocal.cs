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
        private readonly bool _conferido;
        private readonly ClassificacaoDeShaft _classificacao;
        private bool _marcado;

        internal LinhaDeLocal(LocalAnalisado local, int ordem, ResultadoDaAnalise resultado)
        {
            Local = local;
            Ordem = ordem;
            _conferido = resultado.Conferido;
            _classificacao = resultado.Classificacao(local);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        internal LocalAnalisado Local { get; }
        /// <summary>O lugar na ordem da análise.</summary>
        internal int Ordem { get; }

        public string Nome => Local.Lugar?.Nome ?? TextoDeShafts.DoLocal(Local.Local);
        public bool SegundaLinha => Local.Lugar?.SegundaLinha == true;
        internal bool Recolhida => Local.Lugar?.PertoDe != null;
        public string Dica => Recolhida ? "perto de " + Local.Lugar.PertoDe : null;
        public double? DistanciaM => Local.Lugar?.DistanciaMm / 1000;
        public double? RotaM => Local.ComprimentoMm / 1000;
        public int? Vigas => Local.Viavel ? Local.Vigas.Count : (int?)null;
        public int? Paredes => Local.Viavel ? Local.Travessias.Count : (int?)null;
        public double? SobraCm => TextoDeShafts.SobraInteiraMm(Local) / 10;
        /// <summary>Nulo sem descida, como o motivo dele.</summary>
        public string RetoAte => Local.Descida == null ? null : TextoDaDescida.Valor(Local.Descida) +
            (Local.Lugar != null && !_conferido ? "\nnão conferido" : "");
        public string MotivoDoRetoAte => Local.Descida == null ? null : TextoDaDescida.Motivo(Local.Descida,
            Local.Lugar == null ? null : Local.Avisos.FirstOrDefault());
        public string Situacao => TextoDeShafts.DaSituacao(Local, _conferido);
        public Brush CorDoMotivo => _classificacao == null ? SystemColors.WindowTextBrush : IndicadorDeShaft.Cor(_classificacao.Classe);
        public string Motivo => _classificacao == null ? MotivoDoLocal : _classificacao.Rotulo + "\n" + MotivoDoLocal;
        private string MotivoDoLocal => Local.Lugar == null || !Local.Viavel ? TextoDeShafts.DoMotivo(Local)
            : Local.Verificacao.JaInserido == null ? MotivoDoRetoAte
            : Local.Verificacao.JaInserido.Length == 0 ? "já inserido" : "já inserido: " + Local.Verificacao.JaInserido;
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
