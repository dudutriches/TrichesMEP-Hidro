using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um local marcado, com o que falta para ele entrar no modelo: o código, a base e a altura.</summary>
    public sealed class ShaftAInserir
    {
        private const double ToleranciaMm = 1, ToleranciaDoEixo = 0.0001;

        private ShaftAInserir(LocalAnalisado analisado, string codigo, AlturasDoPavimento alturas, IdentidadeDoShaft identidade)
        {
            if (!analisado.Viavel || analisado.Verificacao.JaInserido != null ||
                (analisado.ComprimentoMm == null && analisado.Lugar == null))
                throw new ArgumentException("Só entra no modelo o local viável, com rota ou lugar no tipo e ainda não inserido.");
            LocalDeShaft local = analisado.Local;
            MedidaDeAltura piso = alturas.PisoAcabado(local.Centro);
            MedidaDeAltura altura = MedidaDeAltura.Entre(piso, alturas.FundoDaLaje(local.Centro));
            if (altura.Origem == OrigemDaMedida.Ausente)
                throw new InvalidOperationException("O shaft fica numa abertura a mais de 1 m da laje. Informe a altura até a laje e " +
                    $"analise de novo. Local: {TextoDeShafts.DoLocal(analisado)}.");
            Analisado = analisado; Codigo = codigo; AlturaMm = altura.ValorMm; Identidade = identidade;
            Base = new Ponto(local.Centro.X, local.Centro.Y, piso.ValorMm);
        }

        public LocalAnalisado Analisado { get; }
        public string Codigo { get; }
        /// <summary>O centro do retângulo, na cota do piso acabado.</summary>
        public Ponto Base { get; }
        /// <summary>Do piso acabado ao fundo da laje, no centro.</summary>
        public double AlturaMm { get; }
        /// <summary>Quem ele atende, para gravar no modelo. Nula quando a análise não sabe de que aparelho são os tubos.</summary>
        public IdentidadeDoShaft Identidade { get; }
        /// <summary>Do eixo X do modelo até a direção do local, em sentido anti-horário.</summary>
        public double GiroRadianos => Math.Atan2(Analisado.Local.Direcao.Y, Analisado.Local.Direcao.X);

        /// <summary>Um por local, na mesma ordem. Um só sem laje por perto, ou no lugar de outro shaft, recusa todos, com
        /// <see cref="InvalidOperationException"/> e o texto para o usuário.</summary>
        /// <param name="codigosEmUso">Os do projeto inteiro, em qualquer situação.</param>
        /// <param name="existentes">Os do nível no momento da inserção, inclusive os que entraram depois da análise.</param>
        /// <param name="alturas">As que a análise mediu no pavimento dela.</param>
        public static IReadOnlyList<ShaftAInserir> Preparar(IReadOnlyList<LocalAnalisado> locais, IEnumerable<string> codigosEmUso,
            IReadOnlyList<ShaftExistente> existentes, AlturasDoPavimento alturas) =>
            Preparar(locais, codigosEmUso, existentes, alturas, null, existentes);

        /// <param name="daTransicao">Quem os tubos da análise de transição atendem. No tipo, cada linha já diz os aparelhos dela.</param>
        /// <param name="doModelo">Os de todos os níveis: a reserva de um aparelho pode estar em outro andar.</param>
        public static IReadOnlyList<ShaftAInserir> Preparar(IReadOnlyList<LocalAnalisado> locais, IEnumerable<string> codigosEmUso,
            IReadOnlyList<ShaftExistente> existentes, AlturasDoPavimento alturas, IdentidadeDoShaft daTransicao,
            IReadOnlyList<ShaftExistente> doModelo)
        {
            if (locais.Count > 0 && alturas.FaltaAlturaAteALaje)
                throw new InvalidOperationException(AnaliseDeShafts.SemAlturaAteALaje(AnaliseDeShafts.PavimentoAnalisado));
            for (int i = 0; i < locais.Count; i++) RecusarLugarRepetido(locais[i], locais.Skip(i + 1), existentes);
            var shafts = locais.Zip(CodigoDeShaft.Proximos(codigosEmUso, locais.Count), (local, codigo) => new ShaftAInserir(local,
                codigo, alturas, local.Lugar == null ? daTransicao?.No(local.Descida) : IdentidadeDoShaft.DoTipo(local))).ToList();
            for (int i = 0; i < shafts.Count; i++) RecusarSegundoShaft(shafts[i], shafts.Skip(i + 1), doModelo);
            return shafts;
        }

        private static void RecusarSegundoShaft(ShaftAInserir shaft, IEnumerable<ShaftAInserir> outros, IReadOnlyList<ShaftExistente> doModelo)
        {
            var identidade = shaft.Identidade;
            if (identidade == null) return;
            // As linhas da transição são alternativas dos mesmos tubos: marcar duas juntas é comparar no modelo.
            if (shaft.Analisado.Lugar != null && outros.FirstOrDefault(o => o.Identidade?.Disputa(identidade) == true) is ShaftAInserir outro)
                throw new InvalidOperationException(TextoDosInseridos.MarcadoDuasVezes(shaft.Analisado, outro.Analisado));
            if (doModelo.FirstOrDefault(s => s.Situacao != SituacaoDoShaft.Descartado && s.Identidade?.Disputa(identidade) == true)
                is ShaftExistente existente)
                throw new InvalidOperationException(TextoDosInseridos.SegundoShaft(shaft, existente));
        }

        // Com rota, o usuário pode comparar alternativas parcialmente sobrepostas. No tipo, o espaço já está ocupado.
        private static void RecusarLugarRepetido(LocalAnalisado local, IEnumerable<LocalAnalisado> outros,
            IReadOnlyList<ShaftExistente> existentes)
        {
            bool Ocupa(IReadOnlyList<Ponto> retangulo) =>
                local.Lugar == null ? local.Local.Coincide(retangulo) : local.Local.Sobrepoe(retangulo);
            if (outros.FirstOrDefault(o => Ocupa(o.Local.Retangulo)) is LocalAnalisado outro)
                throw new InvalidOperationException($"{TextoDeShafts.DoLocal(local)} e {TextoDeShafts.DoLocal(outro)} ficam no " +
                    "mesmo lugar. Desmarque um dos dois.");
            if (existentes.Any(s => s.Situacao != SituacaoDoShaft.Descartado && Ocupa(s.Retangulo)))
                throw new InvalidOperationException($"Já há um shaft no lugar de {TextoDeShafts.DoLocal(local)}. Analise de novo.");
        }

        /// <summary>A família foi posta na base, a até 1 mm, e o eixo X dela segue a direção do local.</summary>
        public bool FicouEm(Ponto origemMm, Ponto eixoX) => Medida.Comprimento(Base, origemMm) <= ToleranciaMm &&
            Medida.Comprimento(Analisado.Local.Direcao, eixoX) <= ToleranciaDoEixo;
    }
}
