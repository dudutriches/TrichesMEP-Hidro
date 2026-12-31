using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Por que um local não serve, na ordem em que as regras valem.</summary>
    public enum MotivoDeDescarte
    {
        Nenhum, ForaDaLaje, AreaSemShaft, Obstruido, PortaOuJanela, VigaDoPiso, EstruturaAbaixo, SemFolga, SemRota, SemQueda
    }

    public enum SituacaoDoShaft { Sugerido, Aprovado, Descartado }

    /// <summary>Shaft já inserido no pavimento por uma análise anterior.</summary>
    public sealed class ShaftExistente
    {
        public ShaftExistente(string codigo, SituacaoDoShaft situacao, IReadOnlyList<Ponto> retangulo)
        {
            if (!ContornoImplantacao.Valido(retangulo))
                throw new ArgumentException($"O retângulo do shaft {codigo} precisa de três ou mais pontos finitos e de uma área.",
                    nameof(retangulo));
            Codigo = codigo; Situacao = situacao; Retangulo = retangulo.ToList().AsReadOnly();
        }

        /// <param name="identidade">A que ele guarda. Sem ela, só a sobreposição diz de quem é o shaft.</param>
        /// <param name="nivelMm">A cota do nível em que ele está agora. A cópia em outro andar não atende os aparelhos do original.</param>
        /// <param name="id">O do elemento, para dizer qual é qual quando a cópia mantém o código.</param>
        public ShaftExistente(string codigo, SituacaoDoShaft situacao, IReadOnlyList<Ponto> retangulo, IdentidadeDoShaft identidade,
            double nivelMm, string id = null) : this(codigo, situacao, retangulo)
        {
            Id = id;
            if (identidade != null && IdentidadeDoShaft.MesmoNivel(identidade.NivelMm, nivelMm)) Identidade = identidade;
        }

        public string Codigo { get; }
        public SituacaoDoShaft Situacao { get; }
        public IReadOnlyList<Ponto> Retangulo { get; }
        /// <summary>Nula no shaft sem o dado e na cópia que foi para outro andar.</summary>
        public IdentidadeDoShaft Identidade { get; }

        internal string Id { get; }

        internal bool Atende(double tipoMm, int transicao) => Situacao != SituacaoDoShaft.Descartado &&
            Identidade?.Transicao == transicao && IdentidadeDoShaft.MesmoNivel(Identidade.TipoMm, tipoMm);

        /// <summary>Os tubos ficam inteiros dentro dele. Vale a parede do tubo: no shaft do tipo ele desce reto, e as bolsas do desvio
        /// ficam abaixo do piso.</summary>
        internal bool Comporta(IEnumerable<TuboDaDescida> tubos)
        {
            var dentro = new RegiaoEmPlanta(Retangulo);
            return tubos.All(t => dentro.DistanciaComSinalMm(t.Centro) <= Medida.Epsilon - t.ExternoMm / 2);
        }

        /// <summary>Por onde o tubo horizontal não passa: as áreas marcadas e o lugar de cada shaft aprovado, menos o daquele por onde
        /// uma destas prumadas já desce.</summary>
        internal static IReadOnlyList<RegiaoEmPlanta> SemTubo(IReadOnlyList<RegiaoEmPlanta> areas,
            IEnumerable<ShaftExistente> existentes, IEnumerable<Ponto> prumadas) =>
            areas.Concat(existentes.Where(s => s.Situacao == SituacaoDoShaft.Aprovado).Select(s => new RegiaoEmPlanta(s.Retangulo))
                .Where(r => !prumadas.Any(r.Contem))).ToList();
    }

    /// <summary>O que a conferência de um local achou: o primeiro motivo de descarte, quem o causou e os avisos.</summary>
    public sealed class VerificacaoDoLocal
    {
        public VerificacaoDoLocal(MotivoDeDescarte motivo, string referencia, string jaInserido, IReadOnlyList<string> avisos)
            : this(motivo, referencia, jaInserido, FatoDoShaft.DosTextos(avisos)) { }

        internal VerificacaoDoLocal(MotivoDeDescarte motivo, string referencia, string jaInserido, IReadOnlyList<FatoDoShaft> fatos,
            double? passagemGarantidaMm = null, DimensoesDoShaft tamanhoQueResolve = null, bool noMeioDoPavimento = false,
            bool comOutraPrumada = false, bool bastaAProfundidade = false)
        {
            Motivo = motivo; Referencia = referencia; JaInserido = jaInserido; Fatos = fatos;
            PassagemGarantidaMm = passagemGarantidaMm; TamanhoQueResolve = tamanhoQueResolve; NoMeioDoPavimento = noMeioDoPavimento;
            ComOutraPrumada = comOutraPrumada; BastaAProfundidade = bastaAProfundidade;
        }

        public MotivoDeDescarte Motivo { get; }
        /// <summary>O que causou o descarte: elemento, código do shaft, prumada, "destino" ou a laje de que o local sai, "laje do
        /// pavimento" ou "laje do teto". Nulo em área marcada pelo usuário.</summary>
        public string Referencia { get; }
        /// <summary>Código do shaft sugerido que está neste mesmo lugar. O que só sobrepõe o local vira aviso.</summary>
        public string JaInserido { get; }
        /// <summary>O shaft de <see cref="JaInserido"/>, quando ninguém disse que ele atende esta linha: ele só ocupa o lugar dela, e pode
        /// estar deslocado. Nulo nas outras.</summary>
        internal ShaftExistente SoPeloLugar { get; private set; }
        public IReadOnlyList<string> Avisos => Fatos.Select(f => f.Texto).ToList();
        /// <summary>Os avisos, cada um com o que falta para o shaft existir.</summary>
        internal IReadOnlyList<FatoDoShaft> Fatos { get; }
        /// <summary>A mais estreita que a busca de rotas sempre vê. Nula no local que não chegou a ela.</summary>
        internal double? PassagemGarantidaMm { get; }
        /// <summary>Um tamanho de shaft que acaba com o motivo. Nulo quando aumentar o shaft não resolve.</summary>
        internal DimensoesDoShaft TamanhoQueResolve { get; }
        /// <summary>Com a profundidade de <see cref="TamanhoQueResolve"/> e a largura de hoje, o shaft passa neste mesmo lugar.</summary>
        internal bool BastaAProfundidade { get; }
        /// <summary>A viga que ocupa o lugar não é do piso nem do teto: na planta, ele parece livre.</summary>
        internal bool NoMeioDoPavimento { get; }
        /// <summary>A prumada sem queda divide o shaft com outra que tem rota: mais perto dela pode ser longe demais da outra.</summary>
        internal bool ComOutraPrumada { get; }

        internal VerificacaoDoLocal ComoInserido(string codigo, ShaftExistente soPeloLugar) => new VerificacaoDoLocal(Motivo, Referencia, codigo, Fatos,
            PassagemGarantidaMm, TamanhoQueResolve, NoMeioDoPavimento, ComOutraPrumada, BastaAProfundidade) { SoPeloLugar = soPeloLugar };
    }
}
