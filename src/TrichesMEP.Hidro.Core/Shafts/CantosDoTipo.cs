using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Os cantos do ambiente à vista do aparelho, antes de conferir a descida dos tubos.</summary>
    internal static class CantosDoTipo
    {
        internal const double RecuoDoVaoMm = 20;
        private const double AlcanceMm = 3000, ComprimentoMinimoMm = 400, PassoMm = 50;
        private const double AlemDaPontaMm = 10, FracaoDoFundo = 0.4;
        private const double ContatoMm = GeradorDeCandidatos.RecuoDeContatoMm + Medida.Epsilon;

        internal static IEnumerable<(Ponto Quina, LocalDeShaft Local, bool EmDuasParedes, IReadOnlyList<FatoDoShaft> Fatos)> Gerar(
            GeradorDeCandidatos gerador, PavimentoLido pavimento, AmbientesDoPavimento ambientes, Aparelho aparelho,
            DimensoesDoShaft dimensoes, double minimoMm, CancellationToken cancelar)
        {
            if (aparelho.Ambiente == AmbientesDoPavimento.Nenhum || !(gerador.MaiorFaceMm is double maiorMm)) yield break;
            var apoios = Apoios(pavimento);
            var aceitos = new List<(string Apoio, int Face, int Ponta, Ponto Quina)>();
            foreach (DimensoesDoShaft tamanho in Tamanhos(dimensoes, minimoMm, maiorMm))
            {
                cancelar.ThrowIfCancellationRequested();
                foreach (LocalDeShaft local in gerador.Gerar(tamanho, aparelho.Pontos, AlcanceMm))
                {
                    cancelar.ThrowIfCancellationRequested();
                    // Os dois primeiros vértices ficam na face de apoio. Cada um pode ser a quina de um canto.
                    for (int ponta = 0; ponta < 2; ponta++)
                    {
                        Ponto quina = local.Retangulo[ponta];
                        if ((local.PontaNoRecuo != ponta && local.Enchimento?.Ponta != ponta && !Encosta(local, ponta, apoios)) ||
                            aceitos.Any(a => a.Apoio == local.Apoio && a.Face == local.Face &&
                            a.Ponta == ponta && Medida.Horizontal(a.Quina, quina) < GeradorDeCandidatos.MesmaPosicaoMm)) continue;
                        if (ambientes.De(local.Centro) != aparelho.Ambiente || !AoAlcance(local, aparelho.Pontos, apoios)) continue;
                        VerificacaoDoLocal verificacao = gerador.VerificarNoTipo(local);
                        if (verificacao.Motivo != MotivoDeDescarte.Nenhum) continue;
                        aceitos.Add((local.Apoio, local.Face, ponta, quina));
                        // Se cobre a face toda, a outra quina já tem o mesmo lugar em tamanho integral.
                        if (local.Enchimento != null || local.Recuo != null)
                            aceitos.Add((local.Apoio, local.Face, 1 - ponta, local.Retangulo[1 - ponta]));
                        yield return (quina, local, EmDuasParedes(local, apoios), verificacao.Fatos);
                        if (local.Enchimento != null || local.Recuo != null) break;
                    }
                }
            }
        }

        /// <summary>Do mais comprido para o mais curto, sem tentar tamanhos maiores que todas as faces. A medida digitada
        /// menor que o limite de encurtamento ainda vale por si.</summary>
        internal static IEnumerable<DimensoesDoShaft> Tamanhos(DimensoesDoShaft dimensoes, double minimoMm, double maiorMm)
        {
            double larguraMm = dimensoes.LarguraMm;
            minimoMm = Math.Min(larguraMm, Math.Max(ComprimentoMinimoMm, minimoMm));
            if (minimoMm > maiorMm + Medida.Epsilon) yield break;
            if (larguraMm > maiorMm + Medida.Epsilon)
                larguraMm -= Math.Ceiling(Medida.SemRuido(larguraMm - maiorMm) / PassoMm) * PassoMm;
            for (; larguraMm > minimoMm + Medida.Epsilon; larguraMm -= PassoMm)
                yield return new DimensoesDoShaft(larguraMm, dimensoes.ProfundidadeMm);
            yield return new DimensoesDoShaft(minimoMm, dimensoes.ProfundidadeMm);
        }

        /// <summary>O fundo e uma das pontas encostam em parede ou pilar. A face do pilar sozinha e o fundo de um armário não bastam; no
        /// recuo, o retorno da parede pode ser mais curto que o shaft.</summary>
        internal static bool EmDuasParedes(LocalDeShaft local, List<RegiaoEmPlanta> apoios)
        {
            Ponto fundo = Somar(local.Centro, LocalDeShaft.Frente(local.Direcao), -local.Dimensoes.ProfundidadeMm / 2 - AlemDaPontaMm);
            return apoios.Any(a => a.Cobre(fundo, ContatoMm)) && (local.PontaNoRecuo.HasValue && local.Recuo.Armario == null ||
                Encosta(local, 0, apoios) || Encosta(local, 1, apoios));
        }

        /// <summary>Encosta em uma parede só. O enchimento do pilar e o recuo ficam de fora: o nome do lugar já diz qual é.</summary>
        internal static bool ForaDoCanto(LocalAnalisado linha) => linha.Local.Enchimento == null && linha.Local.Recuo == null &&
            !EmDuasParedes(linha.Local, Apoios(linha.Descida.Caminho.Analisado.Pavimento));

        internal static List<RegiaoEmPlanta> Apoios(PavimentoLido pavimento) =>
            pavimento.Apoios.Where(a => !GeradorDeCandidatos.EhParedeFina(a)).Select(a => a.Regiao).ToList();

        /// <summary>A ponta precisa de parede no meio e perto das duas bordas, mesmo na emenda de dois apoios.</summary>
        private static bool Encosta(LocalDeShaft local, int ponta, List<RegiaoEmPlanta> apoios)
        {
            double doCentroMm = local.Dimensoes.LarguraMm / 2 + AlemDaPontaMm;
            Ponto meio = Somar(local.Centro, local.Direcao, ponta == 0 ? -doCentroMm : doCentroMm);
            Ponto frente = LocalDeShaft.Frente(local.Direcao);
            double passoMm = FracaoDoFundo * local.Dimensoes.ProfundidadeMm;
            bool EmParede(Ponto ponto)
            {
                foreach (RegiaoEmPlanta apoio in apoios)
                    if (apoio.Cobre(ponto, ContatoMm)) return true;
                return false;
            }
            return EmParede(meio) && EmParede(Somar(meio, frente, -passoMm)) && EmParede(Somar(meio, frente, passoMm));
        }

        internal static bool AoAlcance(LocalDeShaft local, IReadOnlyList<Ponto> pontos, List<RegiaoEmPlanta> apoios)
        {
            var retangulo = new RegiaoEmPlanta(local.Retangulo);
            if (!pontos.Any(p => Medida.SemRuido(retangulo.DistanciaMm(p)) <= AlcanceMm)) return false;
            foreach (Ponto ponto in pontos)
            {
                Ponto[] vista = { ponto, local.Centro };
                if (!apoios.Any(a => a.Sobrepoe(vista))) return true;
            }
            return false;
        }
    }
}
