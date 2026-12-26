using System.ComponentModel;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Um local na tela. As propriedades públicas são as que as tabelas leem: número fica número, para ordenar, e o
    /// reprovado, que não tem rota, não tem nenhum.</summary>
    internal sealed class LinhaDeLocal : INotifyPropertyChanged
    {
        private readonly bool _conferido;
        private bool _marcado;

        internal LinhaDeLocal(LocalAnalisado local, int ordem, bool conferido) { Local = local; Ordem = ordem; _conferido = conferido; }

        public event PropertyChangedEventHandler PropertyChanged;

        internal LocalAnalisado Local { get; }
        /// <summary>O lugar na ordem da análise.</summary>
        internal int Ordem { get; }

        public string Nome => TextoDeShafts.DoLocal(Local.Local);
        public double? RotaM => Local.ComprimentoMm / 1000;
        public int? Vigas => Local.Viavel ? Local.Vigas.Count : (int?)null;
        public int? Paredes => Local.Viavel ? Local.Travessias.Count : (int?)null;
        public double? SobraCm => TextoDeShafts.SobraInteiraMm(Local) / 10;
        /// <summary>Nulo sem descida, como o motivo dele.</summary>
        public string RetoAte => Local.Descida == null ? null : TextoDaDescida.Valor(Local.Descida);
        public string MotivoDoRetoAte => Local.Descida == null ? null : TextoDaDescida.Motivo(Local.Descida);
        public string Situacao => TextoDeShafts.DaSituacao(Local, _conferido);
        public string Motivo => TextoDeShafts.DoMotivo(Local);
        public string NomeDaCaixa => "Marcar " + Nome;
        /// <summary>A linha inteira: é daqui que o leitor de tela tira o nome dela.</summary>
        public override string ToString() => $"{Nome}   {TextoDeShafts.DaLinha(Local)}" +
            (Local.Descida == null ? "" : "   " + TextoDaDescida.Observacao(Local.Descida));

        /// <summary>O que pede forro mais baixo é viável, e quem decide é o usuário.</summary>
        public bool PodeMarcar => Local.Viavel && Local.Verificacao.JaInserido == null;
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
