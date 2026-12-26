using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Uma posição de shaft com as prumadas já conferidas, antes de ordenar os cantos.</summary>
    internal sealed class OpcaoDoTipo
    {
        private const double RecuoDaLoucaMm = 50, AcrescimoDaLoucaMm = 1000;

        internal OpcaoDoTipo(PedidoPorAparelho pedido, Aparelho aparelho, LocalDeShaft local, Ponto quina, VaoFechado vao,
            IReadOnlyList<string> avisos)
        {
            Aparelho = aparelho; Local = local; Quina = quina; Vao = vao;
            var retangulo = new RegiaoEmPlanta(local.Retangulo);
            Ponto perto = aparelho.Pontos.OrderBy(p => Medida.SemRuido(retangulo.DistanciaMm(p))).First();
            DistanciaMm = Medida.SemRuido(retangulo.DistanciaMm(perto));
            Descida = DescidaReta.NaMelhorPosicao(local, Tubos(pedido, aparelho.Tipo, vao != null), perto, pedido.Caminho);
            var motivos = new List<string>();
            if (vao != null)
            {
                string nome = vao.Cheio ? "bloco" : "vão";
                motivos.Add((vao.Cheio ? "bloco de parede" : "vão fechado") + " na arquitetura: confira se é shaft");
                if (DoVizinho) motivos.Add(nome + " do ambiente ao lado: confira");
                else if (vao.Donos.Count > 1) motivos.Add(nome + " dividido com o ambiente ao lado: confira");
            }

            double ateMm = local.Dimensoes.LarguraMm / 2 - RecuoDaLoucaMm;
            Ponto inicio = Somar(local.Centro, local.Direcao, -ateMm), fim = Somar(local.Centro, local.Direcao, ateMm);
            foreach (PecaLida peca in pedido.Caminho.Analisado.Pecas)
            {
                if (peca.Tipo is TipoDePeca.Chuveiro or TipoDePeca.Box || !peca.Corpo.Cobre(inicio, fim, Medida.Epsilon)) continue;
                if (peca.Tipo != TipoDePeca.Bancada) ComLouca = true;
                string nome = peca.Referencia.Split(new[] { " (" }, StringSplitOptions.None)[0].ToLowerInvariant();
                motivos.Add($"em cima de {nome}: confira");
            }
            Avisos = motivos.Concat(avisos).Distinct().ToList();
        }

        internal Aparelho Aparelho { get; }
        internal LocalDeShaft Local { get; }
        internal Ponto Quina { get; }
        internal VaoFechado Vao { get; }
        internal bool DoVizinho => Vao != null && Vao.Donos.Count > 0 && !Vao.Donos.Contains(Aparelho.Ambiente);
        internal double DistanciaMm { get; }
        internal bool ComLouca { get; }
        internal double OrdemMm => Math.Round(DistanciaMm) + (ComLouca ? AcrescimoDaLoucaMm : 0);
        internal DescidaReta Descida { get; }
        internal bool Desce => Descida.Vencidos > 0;
        internal IReadOnlyList<string> Avisos { get; }
        internal int QuantosAvisos => Avisos.Count + Descida.Avisos.Count + Descida.DeFora.Count;

        internal LocalAnalisado Linha(bool segunda = false)
        {
            var lugar = new LugarNoTipo(segunda ? "outro canto" : Aparelho.Nome, new[] { Aparelho }, DistanciaMm, segunda, Vao != null, null);
            var verificacao = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>());
            return new LocalAnalisado(Local, verificacao, Array.Empty<Rota>(), null, Avisos, 0, Descida, lugar);
        }

        private static IReadOnlyList<TuboPedido> Tubos(PedidoPorAparelho pedido, TipoDeAparelho tipo, bool vao)
        {
            var rede = tipo switch
            {
                TipoDeAparelho.Pia => RedeDaPrumada.Gordura,
                TipoDeAparelho.Servico => RedeDaPrumada.Servico,
                _ => RedeDaPrumada.Esgoto
            };
            var tubos = new List<TuboPedido>();
            void SomarTubo(RedeDaPrumada r, bool opcional) => tubos.Add(new TuboPedido(r, 100, TuboPedido.ExternoDoDn100Mm, opcional));
            for (int i = 0; i < pedido.TubosDeEsgoto; i++) SomarTubo(rede, vao && i > 0);
            if (vao) SomarTubo(RedeDaPrumada.Ventilacao, true);
            for (int i = 0; i < pedido.TubosDePluvial; i++) SomarTubo(RedeDaPrumada.Pluvial, vao);
            if (!vao) SomarTubo(RedeDaPrumada.Ventilacao, true);
            return tubos;
        }
    }
}
