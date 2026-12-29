using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um pavimento da descida: o que foi lido nele e o que o usuário marcou.</summary>
    public sealed class PavimentoDaDescida
    {
        /// <param name="pecas">Só as deste pavimento: <see cref="PecaLida.DoPavimento"/>.</param>
        public PavimentoDaDescida(string nome, PavimentoLido pavimento, IReadOnlyList<RegiaoEmPlanta> areasSemShaft,
            IReadOnlyList<RegiaoEmPlanta> vagas, IReadOnlyList<PecaLida> pecas)
        {
            Nome = nome;
            Pavimento = pavimento ?? throw new ArgumentNullException(nameof(pavimento));
            AreasSemShaft = areasSemShaft.ToList().AsReadOnly();
            Vagas = vagas.ToList().AsReadOnly();
            Pecas = pecas.ToList().AsReadOnly();
            _paraConferir = new Lazy<IReadOnlyList<PecaLida>>(() => ContatosDaArquitetura.PecasDesteNivel(this));
        }

        public string Nome { get; }
        public PavimentoLido Pavimento { get; }
        public IReadOnlyList<RegiaoEmPlanta> AreasSemShaft { get; }
        public IReadOnlyList<RegiaoEmPlanta> Vagas { get; }
        public IReadOnlyList<PecaLida> Pecas { get; }
        private readonly Lazy<IReadOnlyList<PecaLida>> _paraConferir;
        internal IReadOnlyList<PecaLida> PecasParaConferir => _paraConferir.Value;
    }

    /// <summary>Por onde a prumada desce, do pavimento analisado à saída do esgoto.</summary>
    public sealed class CaminhoDaDescida
    {
        /// <param name="pavimentos">De cima para baixo, sem o analisado. Vazio quando a saída fica logo abaixo dele.</param>
        /// <param name="areasSemTubo">Valem em todos os pavimentos do caminho. No analisado, quem as confere é quem escolhe o lugar do
        /// shaft.</param>
        public CaminhoDaDescida(PavimentoDaDescida analisado, IReadOnlyList<PavimentoDaDescida> pavimentos, SaidaDoEsgoto saida,
            IReadOnlyList<RegiaoEmPlanta> areasSemTubo)
        {
            Analisado = analisado ?? throw new ArgumentNullException(nameof(analisado));
            Pavimentos = pavimentos.ToList().AsReadOnly();
            Saida = saida ?? throw new ArgumentNullException(nameof(saida));
            AreasSemTubo = areasSemTubo.ToList().AsReadOnly();
            Barreiras = RegioesDaBarreira.De(this);
        }

        public PavimentoDaDescida Analisado { get; }
        public IReadOnlyList<PavimentoDaDescida> Pavimentos { get; }
        public SaidaDoEsgoto Saida { get; }
        public IReadOnlyList<RegiaoEmPlanta> AreasSemTubo { get; }
        /// <summary>A laje do analisado e, depois, cada pavimento do caminho. Servem a todos os shafts.</summary>
        internal IReadOnlyList<RegioesDaBarreira> Barreiras { get; }
        /// <summary>Os shafts que já estão no analisado. A montagem do desvio contorna os aprovados.</summary>
        internal IReadOnlyList<ShaftExistente> Existentes { get; private set; } = Array.Empty<ShaftExistente>();

        internal CaminhoDaDescida ComExistentes(IReadOnlyList<ShaftExistente> existentes)
        {
            if (Existentes.SequenceEqual(existentes)) return this;
            var copia = (CaminhoDaDescida)MemberwiseClone();
            copia.Existentes = existentes;
            return copia;
        }
    }
}
