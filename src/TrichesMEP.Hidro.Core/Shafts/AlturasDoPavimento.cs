using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public enum OrigemDaMedida { Ausente, Lida, Informada }

    /// <summary>Uma cota, ou a altura entre duas. O valor de uma medida ausente não serve para conta.</summary>
    public readonly struct MedidaDeAltura
    {
        internal MedidaDeAltura(double valorMm, OrigemDaMedida origem) { ValorMm = valorMm; Origem = origem; }

        public double ValorMm { get; }
        public OrigemDaMedida Origem { get; }

        /// <summary>Ausente quando falta uma das cotas; informada quando uma delas é.</summary>
        internal static MedidaDeAltura Entre(MedidaDeAltura baixo, MedidaDeAltura alto)
        {
            if (baixo.Origem == OrigemDaMedida.Ausente || alto.Origem == OrigemDaMedida.Ausente) return default;
            bool informada = baixo.Origem == OrigemDaMedida.Informada || alto.Origem == OrigemDaMedida.Informada;
            return new MedidaDeAltura(alto.ValorMm - baixo.ValorMm, informada ? OrigemDaMedida.Informada : OrigemDaMedida.Lida);
        }
    }

    /// <summary>Do menor ao maior valor de uma altura no pavimento. É informada quando algum valor é.</summary>
    public sealed class FaixaDeAltura
    {
        private FaixaDeAltura(IReadOnlyList<MedidaDeAltura> medidas)
        {
            MinimoMm = medidas.Min(m => m.ValorMm); MaximoMm = medidas.Max(m => m.ValorMm);
            Origem = medidas.Any(m => m.Origem == OrigemDaMedida.Informada) ? OrigemDaMedida.Informada : OrigemDaMedida.Lida;
        }

        public double MinimoMm { get; }
        public double MaximoMm { get; }
        public OrigemDaMedida Origem { get; }

        /// <summary>Nula quando todas as medidas são ausentes.</summary>
        internal static FaixaDeAltura De(IEnumerable<MedidaDeAltura> medidas)
        {
            var presentes = medidas.Where(m => m.Origem != OrigemDaMedida.Ausente).ToList();
            return presentes.Count == 0 ? null : new FaixaDeAltura(presentes);
        }
    }

    /// <summary>Alturas em cada ponto do pavimento, porque a laje, o forro e o piso mudam dentro dele.</summary>
    public sealed class AlturasDoPavimento
    {
        private const double PassoDaAmostraMm = 500;
        private const double EspessuraDoForroInformadoMm = 50; // com a fixação
        private const double LajeProximaMm = 1000; // em abertura
        private const double ForroOuPisoProximoMm = 300; // os dois param na face da parede

        private readonly PavimentoLido _pavimento;
        private readonly AlturasInformadas _informadas;
        private readonly IReadOnlyList<Prisma> _forros, _pisos;

        public AlturasDoPavimento(PavimentoLido pavimento, AlturasInformadas informadas)
        {
            _pavimento = pavimento; _informadas = informadas;
            _forros = pavimento.Da(CategoriaDoPrisma.Forro);
            _pisos = pavimento.Da(CategoriaDoPrisma.Piso);

            var amostras = Amostrar(pavimento).ToList();
            Entreforro = FaixaDeAltura.De(amostras.Select(p => MedidaDeAltura.Entre(TopoDoForro(p), FundoDaLaje(p))));
            PeDireito = FaixaDeAltura.De(amostras.Select(p => MedidaDeAltura.Entre(PisoAcabado(p), FundoDoForro(p))));
            AlturaLivreAteALaje = FaixaDeAltura.De(amostras.Select(p => MedidaDeAltura.Entre(PisoAcabado(p), FundoDaLaje(p))));
            AlturaSobViga = FaixaDeAltura.De(pavimento.VigasDoTeto.Select(v =>
                MedidaDeAltura.Entre(PisoAcabado(Centro(v.Regiao)), new MedidaDeAltura(v.FundoMm, OrigemDaMedida.Lida))));
            FaltaPeDireito = amostras.Any(p => TopoDoForro(p).Origem == OrigemDaMedida.Ausente);
            FaltaAlturaAteALaje = pavimento.LajesDoTeto.Count == 0 && informadas.AlturaAteALajeMm == null;
            bool faltaPiso = amostras.Any(p => PisoLido(p) == null);
            Avisos = Array.AsReadOnly(faltaPiso
                ? new[] { "Onde não há piso acabado lido, as alturas partem da cota do nível." } : Array.Empty<string>());
        }

        /// <summary>Do topo do forro ao fundo da laje. As outras faixas partem do piso acabado, e todas são nulas quando não há
        /// o que medir.</summary>
        public FaixaDeAltura Entreforro { get; }
        public FaixaDeAltura PeDireito { get; }
        /// <summary>Uma medida por viga do teto, com o piso acabado do meio dela.</summary>
        public FaixaDeAltura AlturaSobViga { get; }
        public FaixaDeAltura AlturaLivreAteALaje { get; }
        /// <summary>Alguma parte do pavimento não tem forro lido nem pé-direito informado.</summary>
        public bool FaltaPeDireito { get; }
        /// <summary>Nenhuma laje do teto foi lida, e a altura até ela não foi informada.</summary>
        public bool FaltaAlturaAteALaje { get; }
        public IReadOnlyList<string> Avisos { get; }

        /// <summary>Cota do piso mais alto no ponto. Sem piso lido, a do nível.</summary>
        public MedidaDeAltura PisoAcabado(Ponto ponto) => new MedidaDeAltura(PisoLido(ponto) ?? _pavimento.NivelMm, OrigemDaMedida.Lida);

        /// <summary>Cota da laje mais baixa sobre o ponto ou a menos de <paramref name="alcanceMm"/> dele.</summary>
        public MedidaDeAltura FundoDaLaje(Ponto ponto, double alcanceMm = 0) =>
            LidaOuInformada(ponto, _informadas.AlturaAteALajeMm,
                () => NoPonto(_pavimento.LajesDoTeto, ponto, alcanceMm, LajeProximaMm).Min(l => (double?)l.FundoMm));

        /// <summary>Cota do forro mais alto sobre o ponto ou a menos de <paramref name="alcanceMm"/> dele.</summary>
        public MedidaDeAltura TopoDoForro(Ponto ponto, double alcanceMm = 0) =>
            LidaOuInformada(ponto, _informadas.PeDireitoMm + EspessuraDoForroInformadoMm,
                () => NoPonto(_forros, ponto, alcanceMm, ForroOuPisoProximoMm).Max(f => (double?)f.TopoMm));

        private MedidaDeAltura FundoDoForro(Ponto ponto) =>
            LidaOuInformada(ponto, _informadas.PeDireitoMm,
                () => NoPonto(_forros, ponto, 0, ForroOuPisoProximoMm).Min(f => (double?)f.FundoMm));

        private double? PisoLido(Ponto ponto) => NoPonto(_pisos, ponto, 0, ForroOuPisoProximoMm).Max(p => (double?)p.TopoMm);

        private MedidaDeAltura LidaOuInformada(Ponto ponto, double? alturaInformadaMm, Func<double?> lerCotaMm)
        {
            double? cotaLidaMm = _informadas.EmTodoOPavimento && alturaInformadaMm.HasValue ? null : lerCotaMm();
            if (cotaLidaMm.HasValue) return new MedidaDeAltura(cotaLidaMm.Value, OrigemDaMedida.Lida);
            if (alturaInformadaMm == null) return default;
            return new MedidaDeAltura(PisoAcabado(ponto).ValorMm + alturaInformadaMm.Value, OrigemDaMedida.Informada);
        }

        // Sem nenhum no alcance, vale o mais próximo até o limite. No meio de uma parede, os dois lados empatam e contam.
        private static IEnumerable<Prisma> NoPonto(IReadOnlyList<Prisma> lidos, Ponto ponto, double alcanceMm, double limiteMm)
        {
            var noAlcance = lidos.Where(e => e.Regiao.Cobre(ponto, alcanceMm)).ToList();
            if (noAlcance.Count > 0) return noAlcance;
            var vizinhos = lidos.Where(e => e.Regiao.Cobre(ponto, limiteMm + Medida.Epsilon))
                .Select(e => (Elemento: e, DistanciaMm: e.Regiao.DistanciaMm(ponto))).OrderBy(v => v.DistanciaMm).ToList();
            return vizinhos.TakeWhile(v => v.DistanciaMm <= vizinhos[0].DistanciaMm + Medida.Epsilon).Select(v => v.Elemento);
        }

        // Sobre as lajes do teto ou, sem laje lida, em toda a área lida. Dentro da estrutura não há forro para medir.
        private static IEnumerable<Ponto> Amostrar(PavimentoLido pavimento)
        {
            var lajes = pavimento.LajesDoTeto;
            var estrutura = pavimento.Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural);
            var vertices = (lajes.Count > 0 ? lajes : pavimento.Elementos).SelectMany(e => e.Regiao.Contorno).ToList();
            if (vertices.Count == 0) yield break;
            double x1 = vertices.Max(v => v.X), y0 = vertices.Min(v => v.Y), y1 = vertices.Max(v => v.Y);
            for (double x = vertices.Min(v => v.X) + PassoDaAmostraMm / 2; x < x1; x += PassoDaAmostraMm)
                for (double y = y0 + PassoDaAmostraMm / 2; y < y1; y += PassoDaAmostraMm)
                {
                    var ponto = new Ponto(x, y, 0);
                    if ((lajes.Count == 0 || lajes.Any(l => l.Regiao.Contem(ponto))) && !estrutura.Any(e => e.Regiao.Contem(ponto)))
                        yield return ponto;
                }
        }

        private static Ponto Centro(RegiaoEmPlanta regiao) =>
            new Ponto(regiao.Contorno.Average(p => p.X), regiao.Contorno.Average(p => p.Y), 0);
    }
}
