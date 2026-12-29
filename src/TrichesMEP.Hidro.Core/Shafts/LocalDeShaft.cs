using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um lugar para o shaft: o retângulo em planta e o apoio em que ele encosta.</summary>
    public sealed class LocalDeShaft
    {
        public LocalDeShaft(Ponto centro, Ponto direcao, DimensoesDoShaft dimensoes, string apoio, int face, bool doUsuario)
            : this(centro, direcao, dimensoes, apoio, face, doUsuario, null) { }

        private LocalDeShaft(Ponto centro, Ponto direcao, DimensoesDoShaft dimensoes, string apoio, int face, bool doUsuario,
            EnchimentoDePilar enchimento, RecuoNaFace recuo = null, int? ponta = null)
        {
            if (!Medida.Finito(centro)) throw new ArgumentException("O centro do shaft precisa ser finito.", nameof(centro));
            Centro = new Ponto(centro.X, centro.Y, 0); // em planta: o clique traz a cota da vista
            Direcao = Unitario(direcao)
                ?? throw new ArgumentException("A direção do shaft precisa de comprimento em planta.", nameof(direcao));
            Dimensoes = dimensoes ?? throw new ArgumentNullException(nameof(dimensoes));
            Apoio = apoio; Face = face; DoUsuario = doUsuario;
            Enchimento = enchimento; Recuo = recuo; PontaNoRecuo = ponta;
            Retangulo = Array.AsReadOnly(Recuado(0, 0));
        }

        /// <summary>O lugar de um shaft que já está no modelo.</summary>
        internal static LocalDeShaft De(IReadOnlyList<Ponto> retangulo, string apoio = null, int face = -1) =>
            new LocalDeShaft(Aparelho.Media(retangulo), Vetor(retangulo[0], retangulo[1]),
                new DimensoesDoShaft(Medida.Horizontal(retangulo[0], retangulo[1]), Medida.Horizontal(retangulo[1], retangulo[2])),
                apoio, face, false);

        public Ponto Centro { get; }
        /// <summary>Unitário ao longo da largura. A frente do shaft olha para (Direcao.Y, −Direcao.X).</summary>
        public Ponto Direcao { get; }
        public DimensoesDoShaft Dimensoes { get; }
        public IReadOnlyList<Ponto> Retangulo { get; }
        /// <summary>Referência do pilar ou da parede; nulo quando o shaft fica solto no ambiente.</summary>
        public string Apoio { get; }
        /// <summary>Índice da face no contorno do apoio, em sentido anti-horário e sem vértice repetido ou alinhado; −1 quando
        /// solto.</summary>
        public int Face { get; }
        public bool DoUsuario { get; }
        internal EnchimentoDePilar Enchimento { get; }
        internal RecuoNaFace Recuo { get; }
        internal int? PontaNoRecuo { get; }
        internal double AvancoMm => Medida.SemRuido(Math.Max(0, Dimensoes.ProfundidadeMm - (Recuo?.FundoMm ?? 0)));

        internal LocalDeShaft ComEntorno(EnchimentoDePilar enchimento, RecuoNaFace recuo = null, int? ponta = null) =>
            enchimento == null && recuo == null ? this :
                new LocalDeShaft(Centro, Direcao, Dimensoes, Apoio, Face, DoUsuario, enchimento, recuo, ponta);

        /// <summary>Os lugares de um tubo do shaft, na fila centrada nas duas direções.</summary>
        internal LugaresDoTubo Lugares(double externoMm, IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            var (naLarguraMm, naProfundidadeMm) = Dimensoes.DoTuboABordaPorDirecaoMm(prumadas);
            double doCentroMm = Math.Max(0, (Dimensoes.LarguraMm - externoMm) / 2 - naLarguraMm);
            return new LugaresDoTubo(Somar(Centro, Direcao, -doCentroMm), Somar(Centro, Direcao, doCentroMm),
                Math.Min(naLarguraMm, naProfundidadeMm));
        }

        /// <summary>À direita de quem segue a direção: o lado de fora de um contorno anti-horário.</summary>
        internal static Ponto Frente(Ponto direcao) => new Ponto(direcao.Y, -direcao.X, 0);

        /// <summary>O mesmo lugar, em qualquer apoio: cada canto de um retângulo tem um canto do outro na mesma posição.</summary>
        internal bool Coincide(IReadOnlyList<Ponto> retangulo)
        {
            bool TemCantoEm(IReadOnlyList<Ponto> cantos, Ponto posicao) =>
                cantos.Any(c => Medida.Horizontal(c, posicao) < GeradorDeCandidatos.MesmaPosicaoMm);
            return Retangulo.All(c => TemCantoEm(retangulo, c)) && retangulo.All(c => TemCantoEm(Retangulo, c));
        }

        /// <summary>O mesmo lugar, encostado na mesma face, com esta profundidade a mais.</summary>
        internal LocalDeShaft MaisFundo(double maisMm) => new LocalDeShaft(Somar(Centro, Frente(Direcao), maisMm / 2), Direcao,
            new DimensoesDoShaft(Dimensoes.LarguraMm, Dimensoes.ProfundidadeMm + maisMm), Apoio, Face, DoUsuario);

        /// <summary>Os dois ocupam uma parte em comum. Encostar não conta.</summary>
        internal bool Sobrepoe(IReadOnlyList<Ponto> retangulo) => ContornoImplantacao.Sobrepoe(retangulo,
            Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm));

        /// <summary>Recorta o shaft existente pelas quatro faces deste, em sentido horário, mesmo em planta girada.</summary>
        internal double AreaEmComumMm2(IReadOnlyList<Ponto> contorno)
        {
            for (int i = 0; i < Retangulo.Count && contorno.Count > 0; i++)
            {
                var inicio = Retangulo[i];
                var lado = Vetor(inicio, Retangulo[(i + 1) % Retangulo.Count]);
                double Sinal(Ponto p) => Cross(lado, Vetor(inicio, p));
                var dentro = new List<Ponto>();
                var a = contorno.Last();
                double sa = Sinal(a);
                foreach (Ponto b in contorno)
                {
                    double sb = Sinal(b);
                    if ((sa > 0) != (sb > 0)) dentro.Add(Somar(a, Vetor(a, b), sa / (sa - sb)));
                    if (sb <= 0) dentro.Add(b);
                    a = b; sa = sb;
                }
                contorno = dentro;
            }
            return ContornosEmPlanta.AreaMm2(contorno);
        }

        /// <summary>O retângulo com as bordas recuadas para dentro: as duas das pontas da largura e as duas da profundidade. A
        /// medida negativa alarga.</summary>
        internal Ponto[] Recuado(double naLarguraMm, double naProfundidadeMm)
        {
            double meiaLarguraMm = Dimensoes.LarguraMm / 2 - naLarguraMm;
            double meiaProfundidadeMm = Dimensoes.ProfundidadeMm / 2 - naProfundidadeMm;
            Ponto Canto(double naLargura, double naProfundidade) => Somar(
                Somar(Centro, Direcao, naLargura * meiaLarguraMm), Frente(Direcao), naProfundidade * meiaProfundidadeMm);
            return new[] { Canto(-1, -1), Canto(1, -1), Canto(1, 1), Canto(-1, 1) };
        }
    }
}
