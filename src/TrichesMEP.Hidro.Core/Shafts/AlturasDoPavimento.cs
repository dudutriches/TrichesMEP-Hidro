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
        internal const double CelulaDaGradeMm = 100; // a grade de rotas usa as mesmas células
        private const double PassoDaAmostraMm = 500;
        private const double EspessuraDoForroInformadoMm = 50; // com a fixação
        private const double LajeProximaMm = 1000; // em abertura

        private readonly PavimentoLido _pavimento;
        private readonly AlturasInformadas _informadas;
        private readonly IReadOnlyList<Prisma> _forros, _pisos;
        private readonly IndiceEmPlanta<Prisma> _lajesPerto, _forrosPerto, _pisosPerto, _paredesEPilares;

        public AlturasDoPavimento(PavimentoLido pavimento, AlturasInformadas informadas)
        {
            _pavimento = pavimento; _informadas = informadas;
            _forros = pavimento.Da(CategoriaDoPrisma.Forro);
            _pisos = pavimento.Da(CategoriaDoPrisma.Piso);
            _lajesPerto = new IndiceEmPlanta<Prisma>(pavimento.LajesDoTeto, e => e.Regiao.Contorno, LajeProximaMm + Medida.Epsilon);
            _forrosPerto = new IndiceEmPlanta<Prisma>(_forros, e => e.Regiao.Contorno, PavimentoLido.ForroOuPisoProximoMm + Medida.Epsilon);
            _pisosPerto = new IndiceEmPlanta<Prisma>(_pisos, e => e.Regiao.Contorno, PavimentoLido.ForroOuPisoProximoMm + Medida.Epsilon);
            _paredesEPilares = new IndiceEmPlanta<Prisma>(
                pavimento.Da(CategoriaDoPrisma.ParedeLeve, CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.Pilar),
                e => e.Regiao.Contorno, 0);

            var amostras = Amostrar(PassoDaAmostraMm).ToList();
            Entreforro = FaixaDeAltura.De(amostras.Select(p => MedidaDeAltura.Entre(TopoDoForro(p), FundoDaLaje(p))));
            PeDireito = FaixaDeAltura.De(amostras.Select(p => MedidaDeAltura.Entre(PisoAcabado(p), FundoDoForro(p))));
            AlturaLivreAteALaje = FaixaDeAltura.De(amostras.Select(p => MedidaDeAltura.Entre(PisoAcabado(p), FundoDaLaje(p))));
            AlturaSobViga = FaixaDeAltura.De(pavimento.VigasDoTeto.Select(v =>
                MedidaDeAltura.Entre(PisoAcabado(Centro(v.Regiao)), new MedidaDeAltura(v.FundoMm, OrigemDaMedida.Lida))));
            // Em cada célula da grade, porque a rota não passa na que fica sem forro. O pé-direito informado cobre todas.
            // Sem nenhum forro lido, ou nenhum piso, a resposta não depende da amostra, que é vazia quando só há paredes.
            FaltaPeDireito = informadas.PeDireitoMm == null && (_forros.Count == 0 ||
                Amostrar(CelulaDaGradeMm).Any(p => TopoDoForro(p).Origem == OrigemDaMedida.Ausente));
            FaltaAlturaAteALaje = pavimento.LajesDoTeto.Count == 0 && informadas.AlturaAteALajeMm == null;
            var avisos = new List<string>();
            if (_pisos.Count == 0 || amostras.Any(p => PisoLido(p) == null))
                avisos.Add("Onde não há piso acabado lido, as alturas partem da cota do nível. Confira se ela é a do piso acabado.");
            if (Entreforro?.MinimoMm <= 0)
                avisos.Add("Em parte do pavimento, o forro fica acima do fundo da laje: confira as alturas.");
            Avisos = avisos.AsReadOnly();
        }

        internal AlturasInformadas Informadas => _informadas;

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
            LidaOuInformada(ponto, _informadas.AlturaAteALajeMm, _informadas.LajeEmTodoOPavimento,
                () => NoPonto(_lajesPerto, ponto, alcanceMm, LajeProximaMm).Min(l => (double?)l.FundoMm));

        /// <summary>Cota do forro mais alto sobre o ponto ou a menos de <paramref name="alcanceMm"/> dele.</summary>
        public MedidaDeAltura TopoDoForro(Ponto ponto, double alcanceMm = 0)
        {
            double? informadaMm = _informadas.PeDireitoMm + EspessuraDoForroInformadoMm;
            MedidaDeAltura topo = LidaOuInformada(ponto, informadaMm, _informadas.PeDireitoEmTodoOPavimento,
                () => NoPonto(_forrosPerto, ponto, alcanceMm, ForroProximoMm(ponto)).Max(f => (double?)f.TopoMm));
            if (topo.Origem != OrigemDaMedida.Lida || !NoAmbienteSemForro(ponto)) return topo;
            // O tubo que só alcança a borda do forro lido já corre no ambiente sem forro: vale o mais alto dos dois.
            MedidaDeAltura informado = Informada(ponto, informadaMm.Value);
            return informado.ValorMm > topo.ValorMm ? informado : topo;
        }

        /// <summary>As lajes e os forros lidos que dão a altura: nenhum quando a informada vale no pavimento inteiro.</summary>
        internal IReadOnlyList<Prisma> LajesQueValem =>
            _informadas.LajeEmTodoOPavimento && _informadas.AlturaAteALajeMm.HasValue ? Array.Empty<Prisma>() : _pavimento.LajesDoTeto;
        internal IReadOnlyList<Prisma> ForrosQueValem =>
            _informadas.PeDireitoEmTodoOPavimento && _informadas.PeDireitoMm.HasValue ? Array.Empty<Prisma>() : _forros;

        private MedidaDeAltura FundoDoForro(Ponto ponto) =>
            LidaOuInformada(ponto, _informadas.PeDireitoMm, _informadas.PeDireitoEmTodoOPavimento,
                () => NoPonto(_forrosPerto, ponto, 0, ForroProximoMm(ponto)).Min(f => (double?)f.FundoMm));

        // Com o pé-direito informado, o ponto fora de forro lido, de parede e de pilar é do ambiente sem forro, e o forro vizinho não
        // vale nele. Sob parede ou pilar, e sem pé-direito informado, o vizinho continua valendo.
        private bool NoAmbienteSemForro(Ponto ponto) => _informadas.PeDireitoMm.HasValue &&
            !_forrosPerto.PertoDe(ponto).Any(e => e.Regiao.Cobre(ponto, 0)) &&
            !_paredesEPilares.PertoDe(ponto).Any(e => e.Regiao.Cobre(ponto, 0));

        private double ForroProximoMm(Ponto ponto) => NoAmbienteSemForro(ponto) ? 0 : PavimentoLido.ForroOuPisoProximoMm;

        private double? PisoLido(Ponto ponto) =>
            NoPonto(_pisosPerto, ponto, 0, PavimentoLido.ForroOuPisoProximoMm).Max(p => (double?)p.TopoMm);

        private MedidaDeAltura LidaOuInformada(Ponto ponto, double? alturaInformadaMm, bool emTodoOPavimento, Func<double?> lerCotaMm)
        {
            double? cotaLidaMm = emTodoOPavimento && alturaInformadaMm.HasValue ? null : lerCotaMm();
            if (cotaLidaMm.HasValue) return new MedidaDeAltura(cotaLidaMm.Value, OrigemDaMedida.Lida);
            return alturaInformadaMm.HasValue ? Informada(ponto, alturaInformadaMm.Value) : default;
        }

        private MedidaDeAltura Informada(Ponto ponto, double alturaMm) =>
            new MedidaDeAltura(PisoAcabado(ponto).ValorMm + alturaMm, OrigemDaMedida.Informada);

        // Sem nenhum no alcance, vale o mais próximo até o limite. No meio de uma parede, os dois lados empatam e contam.
        private static IEnumerable<Prisma> NoPonto(IndiceEmPlanta<Prisma> indice, Ponto ponto, double alcanceMm, double limiteMm)
        {
            var lidos = indice.PertoDe(ponto, Math.Max(alcanceMm, limiteMm + Medida.Epsilon));
            var noAlcance = lidos.Where(e => e.Regiao.Cobre(ponto, alcanceMm)).ToList();
            if (noAlcance.Count > 0) return noAlcance;
            var vizinhos = lidos.Where(e => e.Regiao.Cobre(ponto, limiteMm + Medida.Epsilon))
                .Select(e => (Elemento: e, DistanciaMm: e.Regiao.DistanciaMm(ponto))).OrderBy(v => v.DistanciaMm).ToList();
            return vizinhos.TakeWhile(v => v.DistanciaMm <= vizinhos[0].DistanciaMm + Medida.Epsilon).Select(v => v.Elemento);
        }

        // Sobre as lajes do teto ou, sem laje lida, sobre os pisos e forros. Abertura e viga fora de laje não entram: elevador,
        // escada e viga aparente não têm forro, e a janela pediria o pé-direito em quase todo prédio. Dentro de pilar e de
        // parede estrutural não há forro para medir. Percorre um elemento por vez, porque a envoltória de todos iria até um
        // objeto perdido longe do prédio. Onde dois se sobrepõem, o ponto se repete, e isso não muda nenhuma medida.
        private IEnumerable<Ponto> Amostrar(double passoMm)
        {
            var estrutura = _pavimento.Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural);
            return (_pavimento.LajesDoTeto.Count > 0 ? _pavimento.LajesDoTeto : _pisos.Concat(_forros))
                .SelectMany(e => e.Regiao.CentrosDaMalha(passoMm)).Where(p => !estrutura.Any(e => e.Regiao.Cobre(p, 0)));
        }

        private static Ponto Centro(RegiaoEmPlanta regiao) =>
            new Ponto(regiao.Contorno.Average(p => p.X), regiao.Contorno.Average(p => p.Y), 0);
    }
}
