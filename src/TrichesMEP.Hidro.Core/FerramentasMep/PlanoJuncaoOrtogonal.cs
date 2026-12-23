using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    public sealed class PlanoJuncaoOrtogonal
    {
        private const double ToleranciaDaBocaMm = 0.5;
        // As duas últimas são da inspeção. Só InspecaoHorizontal exige os eixos na mesma cota.
        private enum Operacao { Juncao, PropostaDeElevacao, InspecaoHorizontal, MedidaDaInspecao }
        private static Ponto EmPlanta(Ponto p) => new Ponto(p.X, p.Y, 0);
        private static double ProdutoVetorialXY(Ponto a, Ponto b) => a.X * b.Y - a.Y * b.X;

        public Ponto CentroJuncao { get; }
        public Ponto BocaNoRamal { get; }
        public Ponto DirecaoJusantePrincipal { get; }
        public Ponto DirecaoRamal { get; }
        public Ponto DirecaoBraco { get; }
        public int IndiceMantidoPrincipal { get; }
        public int IndiceMantidoRamal { get; }
        public double DesnivelNoCruzamentoMm { get; }
        public double ComprimentoDiagonalMm { get; }
        public double ElevacaoRamalMm { get; }

        private PlanoJuncaoOrtogonal(Ponto centro, Ponto boca, Ponto jusante, Ponto ramal, Ponto braco,
            int indiceMantidoPrincipal, int indiceMantidoRamal, double desnivel, double comprimentoDiagonal, double elevacaoRamal)
        {
            CentroJuncao = centro;
            BocaNoRamal = boca;
            DirecaoJusantePrincipal = jusante;
            DirecaoRamal = ramal;
            DirecaoBraco = braco;
            IndiceMantidoPrincipal = indiceMantidoPrincipal;
            IndiceMantidoRamal = indiceMantidoRamal;
            DesnivelNoCruzamentoMm = desnivel;
            ComprimentoDiagonalMm = comprimentoDiagonal;
            ElevacaoRamalMm = elevacaoRamal;
        }

        /// <summary>Eixos e deslocamento da boca em mm. Sem a medida das peças, fornece os rumos para a sondagem.</summary>
        public static PlanoJuncaoOrtogonal Calcular(Ponto p0, Ponto p1, Ponto r0, Ponto r1, Ponto cliqueP,
            Ponto cliqueR, bool elevada, Ponto? deslocamentoBocaMm, double minimoMm, bool permitirTrechoInclinado = false) =>
            CalcularPorSelecao(p0, p1, r0, r1, cliqueP, cliqueR, elevada, deslocamentoBocaMm, minimoMm, permitirTrechoInclinado);

        public static PlanoJuncaoOrtogonal CalcularPorSelecao(Ponto p0, Ponto p1, Ponto r0, Ponto r1, Ponto? cliqueP,
            Ponto? cliqueR, bool elevada, Ponto? deslocamentoBocaMm, double minimoMm, bool permitirTrechoInclinado = false) =>
            Planejar(p0, p1, r0, r1, cliqueP, cliqueR, elevada, deslocamentoBocaMm, minimoMm, permitirTrechoInclinado, Operacao.Juncao);

        /// <summary>Para o encaixe direto, mede quanto subir (positivo) ou descer a chegada se as bocas estiverem em cotas distintas.</summary>
        public static PlanoJuncaoOrtogonal ProporElevacao(Ponto p0, Ponto p1, Ponto r0, Ponto r1, Ponto cliqueP,
            Ponto cliqueR, bool elevada, Ponto deslocamentoBocaMm, double minimoMm) =>
            ProporElevacaoPorSelecao(p0, p1, r0, r1, cliqueP, cliqueR, elevada, deslocamentoBocaMm, minimoMm);

        public static PlanoJuncaoOrtogonal ProporElevacaoPorSelecao(Ponto p0, Ponto p1, Ponto r0, Ponto r1, Ponto? cliqueP,
            Ponto? cliqueR, bool elevada, Ponto deslocamentoBocaMm, double minimoMm) =>
            Planejar(p0, p1, r0, r1, cliqueP, cliqueR, elevada, deslocamentoBocaMm, minimoMm, false, Operacao.PropostaDeElevacao);

        /// <summary>Encontro em nível, com tampão na continuação do coletor oposta ao lado mantido.</summary>
        public static PlanoJuncaoOrtogonal CalcularInspecaoHorizontal(Ponto p0, Ponto p1, Ponto r0, Ponto r1,
            Ponto? cliqueP, Ponto? cliqueR, Ponto? deslocamentoBocaMm, double minimoMm) =>
            Planejar(p0, p1, r0, r1, cliqueP, cliqueR, false, deslocamentoBocaMm, minimoMm, false, Operacao.InspecaoHorizontal);

        /// <summary>Os rumos e o desnível no cruzamento, sem exigir a mesma cota: o que o ajuste do ramal precisa vencer.</summary>
        public static PlanoJuncaoOrtogonal MedirInspecaoHorizontal(Ponto p0, Ponto p1, Ponto r0, Ponto r1,
            Ponto? cliqueP, Ponto? cliqueR, double minimoMm) =>
            Planejar(p0, p1, r0, r1, cliqueP, cliqueR, false, null, minimoMm, false, Operacao.MedidaDaInspecao);

        private static PlanoJuncaoOrtogonal Planejar(Ponto p0, Ponto p1, Ponto r0, Ponto r1, Ponto? cliqueP,
            Ponto? cliqueR, bool elevada, Ponto? deslocamentoBocaMm, double minimoMm, bool permitirTrechoInclinado, Operacao operacao)
        {
            if (!Medida.Finito(p0) || !Medida.Finito(p1) || !Medida.Finito(r0) || !Medida.Finito(r1) ||
                (cliqueP.HasValue && !Medida.Finito(cliqueP.Value)) || (cliqueR.HasValue && !Medida.Finito(cliqueR.Value)) ||
                !Medida.Finito(minimoMm) || minimoMm < 0 ||
                (deslocamentoBocaMm.HasValue && !Medida.Finito(deslocamentoBocaMm.Value)))
                throw new ArgumentException("Coordenada ou comprimento inválido para a junção ortogonal.");

            Ponto principal = Subtrair(p1, p0), ramal = Subtrair(r1, r0);
            double compP = Norma(principal), compR = Norma(ramal);
            double plantaP = Norma(EmPlanta(principal)), plantaR = Norma(EmPlanta(ramal));
            if (plantaP <= Medida.Epsilon || plantaR <= Medida.Epsilon ||
                Math.Min(compP, compR) <= minimoMm)
                throw new InvalidOperationException("Escolha dois tubos retos com comprimento e projeção em planta.");
            bool inspecao = operacao >= Operacao.InspecaoHorizontal;
            if (inspecao && (plantaP <= Math.Abs(principal.Z) || plantaR <= Math.Abs(ramal.Z)))
                throw new InvalidOperationException("Para a inspeção horizontal, selecione dois tubos cujo avanço em planta seja maior que o desnível.");
            Ponto u = Unitario(principal), v = Unitario(ramal);
            double desvio = Math.Abs(Produto(Unitario(EmPlanta(u)), Unitario(EmPlanta(v))));
            if (desvio > Math.Sin(PlanoInspecao.ToleranciaAngularGraus * Math.PI / 180) + 1e-10)
                throw new InvalidOperationException("Os eixos dos dois tubos precisam ser perpendiculares em planta.");

            // Estações em 3D onde os eixos se cruzam em XY. Cada eixo mantém sua própria cota e seu sentido.
            double det = ProdutoVetorialXY(u, v);
            Ponto entre = Subtrair(r0, p0);
            double estacaoP = ProdutoVetorialXY(entre, v) / det;
            double estacaoR = ProdutoVetorialXY(entre, u) / det;
            Ponto cruzamentoP = Somar(p0, Escalar(u, estacaoP));
            Ponto cruzamentoR = Somar(r0, Escalar(v, estacaoR));
            double desnivel = cruzamentoR.Z - cruzamentoP.Z;

            if (operacao == Operacao.InspecaoHorizontal && Math.Abs(desnivel) > ToleranciaDaBocaMm + 1e-8)
                throw new InvalidOperationException("Para a inspeção horizontal, os eixos devem chegar à mesma cota no cruzamento em planta. " +
                    $"A diferença é de {TextoTracadoRamal.Centimetros(Math.Abs(desnivel))}.");

            bool jusanteEmP1;
            if (inspecao)
                jusanteEmP1 = ManterPonta1(estacaoP, compP, cliqueP, cruzamentoP, u, "Clique no lado de saída do coletor que deseja manter.");
            else
                jusanteEmP1 = Math.Abs(principal.Z) > Medida.Epsilon
                    ? principal.Z < 0
                    : ClicouDepois(cliqueP, cruzamentoP, u, "No coletor nivelado, clique no lado da saída.");
            Ponto jusante = jusanteEmP1 ? u : Escalar(u, -1);
            bool manterR1 = ManterPonta1(estacaoR, compR, cliqueR, cruzamentoR, v, "Clique no lado do ramal que deseja manter.");
            Ponto rumoRamal = manterR1 ? v : Escalar(v, -1);
            Ponto braco = elevada
                ? Unitario(Subtrair(new Ponto(0, 0, 1), Unitario(EmPlanta(jusante))))
                : Unitario(Subtrair(rumoRamal, jusante));

            Ponto centro = cruzamentoP, boca = cruzamentoR;
            double comprimentoDiagonal = 0, elevacaoRamal = 0;
            if (deslocamentoBocaMm.HasValue)
            {
                // Transladar a reta de cálculo pela medida entre a junção e a boca do joelho.
                // O cruzamento dessa reta com o ramal determina onde cortar o coletor original.
                Ponto deslocamento = deslocamentoBocaMm.Value;
                if (permitirTrechoInclinado && elevada)
                {
                    // A normal comum elimina as duas estações desconhecidas nos eixos dos tubos.
                    // O que resta nesse sentido deve ser vencido pelo trecho reto entre as duas peças.
                    Ponto normal = Vetorial(u, v);
                    double avanco = Produto(braco, normal);
                    if (Math.Abs(avanco) <= 1e-8)
                        throw new InvalidOperationException("O trecho inclinado não consegue vencer o desnível entre os tubos.");
                    comprimentoDiagonal = Produto(Subtrair(entre, deslocamento), normal) / avanco;
                    if (comprimentoDiagonal <= minimoMm)
                        throw new InvalidOperationException("Não há espaço para um trecho inclinado entre as duas conexões.");
                    deslocamento = Somar(deslocamento, Escalar(braco, comprimentoDiagonal));
                }
                Ponto restante = Subtrair(entre, deslocamento);
                double corte = ProdutoVetorialXY(restante, v) / det;
                double encaixe = ProdutoVetorialXY(restante, u) / det;
                centro = Somar(p0, Escalar(u, corte));
                boca = Somar(r0, Escalar(v, encaixe));
                // Na inspeção a outra boca reta recebe um tubo novo com tampão. O coletor pode
                // terminar antes do corte e ser prolongado desde a ponta mantida.
                double coletorDisponivel = inspecao ? (jusanteEmP1 ? compP - corte : corte) : Math.Min(corte, compP - corte);
                if (coletorDisponivel <= minimoMm)
                    throw new InvalidOperationException(inspecao ? "Falta comprimento no lado do coletor que será mantido."
                        : "Falta comprimento no coletor para inserir a junção entre as pontas.");
                if ((manterR1 ? compR - encaixe : encaixe) <= minimoMm)
                    throw new InvalidOperationException("O joelho ultrapassaria o lado do ramal que deve ser mantido.");
                // As coordenadas XY já coincidem. A diferença assinada entre as duas bocas nesta
                // estação incorpora o recuo das bolsas e a declividade de cada tubo.
                double faltaSubir = centro.Z + deslocamento.Z - boca.Z;
                if (Math.Abs(faltaSubir) > ToleranciaDaBocaMm + 1e-8)
                {
                    if (operacao != Operacao.PropostaDeElevacao)
                        throw new InvalidOperationException("As bocas não coincidem nas cotas dos tubos com estas peças.");
                    elevacaoRamal = faltaSubir;
                    boca = new Ponto(boca.X, boca.Y, boca.Z + elevacaoRamal);
                }
            }
            return new PlanoJuncaoOrtogonal(centro, boca, jusante, rumoRamal, braco, jusanteEmP1 ? 1 : 0,
                manterR1 ? 1 : 0, desnivel, comprimentoDiagonal, elevacaoRamal);
        }

        private static bool ManterPonta1(double estacao, double comprimento, Ponto? clique, Ponto cruzamento, Ponto direcao, string aviso)
        {
            // Quando o cruzamento está fora do trecho ou em uma extremidade, só há um lado a conservar.
            if (estacao <= Medida.Epsilon) return true;
            if (estacao >= comprimento - Medida.Epsilon) return false;
            return ClicouDepois(clique, cruzamento, direcao, aviso);
        }

        private static bool ClicouDepois(Ponto? clique, Ponto cruzamento, Ponto direcao, string aviso)
        {
            if (!clique.HasValue)
                throw new InvalidOperationException("As pontas se sobrepõem nesta vista. Mude para uma vista que mostre as duas pontas. " + aviso);
            // Estação medida em planta: o ajuste de cota desloca o eixo inclinado, mas não o clique, e em 3D trocaria o lado.
            Ponto planta = EmPlanta(direcao);
            double lado = Produto(Subtrair(clique.Value, cruzamento), planta) / Produto(planta, planta);
            if (Math.Abs(lado) <= Medida.Epsilon) throw new InvalidOperationException(aviso);
            return lado > 0;
        }
    }
}
