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

        private ShaftAInserir(LocalAnalisado analisado, string codigo, AlturasDoPavimento alturas)
        {
            if (analisado.ComprimentoMm == null || analisado.Verificacao.JaInserido != null)
                throw new ArgumentException("Só entra no modelo o local com rota e ainda não inserido.");
            LocalDeShaft local = analisado.Local;
            MedidaDeAltura piso = alturas.PisoAcabado(local.Centro);
            MedidaDeAltura altura = MedidaDeAltura.Entre(piso, alturas.FundoDaLaje(local.Centro));
            if (altura.Origem == OrigemDaMedida.Ausente)
                throw new InvalidOperationException("O shaft fica numa abertura a mais de 1 m da laje. Informe a altura até a laje e " +
                    $"analise de novo. Local: {TextoDeShafts.DoLocal(local)}.");
            Analisado = analisado; Codigo = codigo; AlturaMm = altura.ValorMm;
            Base = new Ponto(local.Centro.X, local.Centro.Y, piso.ValorMm);
        }

        public LocalAnalisado Analisado { get; }
        public string Codigo { get; }
        /// <summary>O centro do retângulo, na cota do piso acabado.</summary>
        public Ponto Base { get; }
        /// <summary>Do piso acabado ao fundo da laje, no centro.</summary>
        public double AlturaMm { get; }
        /// <summary>Do eixo X do modelo até a direção do local, em sentido anti-horário.</summary>
        public double GiroRadianos => Math.Atan2(Analisado.Local.Direcao.Y, Analisado.Local.Direcao.X);

        /// <summary>Um por local, na mesma ordem. Um só sem laje por perto, ou no lugar de outro shaft, recusa todos, com
        /// <see cref="InvalidOperationException"/> e o texto para o usuário.</summary>
        /// <param name="codigosEmUso">Os do projeto inteiro, em qualquer situação.</param>
        /// <param name="existentes">Os do nível no momento da inserção, inclusive os que entraram depois da análise.</param>
        /// <param name="alturas">As que a análise mediu no pavimento dela.</param>
        public static IReadOnlyList<ShaftAInserir> Preparar(IReadOnlyList<LocalAnalisado> locais, IEnumerable<string> codigosEmUso,
            IReadOnlyList<ShaftExistente> existentes, AlturasDoPavimento alturas)
        {
            for (int i = 0; i < locais.Count; i++) RecusarLugarRepetido(locais[i].Local, locais.Skip(i + 1), existentes);
            return locais.Zip(CodigoDeShaft.Proximos(codigosEmUso, locais.Count),
                (local, codigo) => new ShaftAInserir(local, codigo, alturas)).ToList();
        }

        // Só o mesmo lugar: quem compara alternativas pode pôr no modelo duas que se sobrepõem em parte.
        private static void RecusarLugarRepetido(LocalDeShaft local, IEnumerable<LocalAnalisado> outros,
            IReadOnlyList<ShaftExistente> existentes)
        {
            if (outros.FirstOrDefault(o => local.Coincide(o.Local.Retangulo)) is LocalAnalisado outro)
                throw new InvalidOperationException($"{TextoDeShafts.DoLocal(local)} e {TextoDeShafts.DoLocal(outro.Local)} ficam no " +
                    "mesmo lugar. Desmarque um dos dois.");
            if (existentes.Any(s => s.Situacao != SituacaoDoShaft.Descartado && local.Coincide(s.Retangulo)))
                throw new InvalidOperationException($"Já há um shaft no lugar de {TextoDeShafts.DoLocal(local)}. Analise de novo.");
        }

        /// <summary>A família foi posta na base, a até 1 mm, e o eixo X dela segue a direção do local.</summary>
        public bool FicouEm(Ponto origemMm, Ponto eixoX) => Medida.Comprimento(Base, origemMm) <= ToleranciaMm &&
            Medida.Comprimento(Analisado.Local.Direcao, eixoX) <= ToleranciaDoEixo;
    }
}
