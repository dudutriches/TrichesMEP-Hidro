using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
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
            _perto = aparelho.Pontos.OrderBy(p => Medida.SemRuido(retangulo.DistanciaMm(p))).First();
            DistanciaMm = Medida.SemRuido(retangulo.DistanciaMm(_perto));
            Descida = Descer(pedido, new[] { aparelho.Tipo });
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
                if (peca.Tipo is not (TipoDePeca.Bacia or TipoDePeca.Lavatorio or TipoDePeca.Pia or TipoDePeca.Tanque
                    or TipoDePeca.Lavadora or TipoDePeca.Bancada) || !peca.Corpo.Cobre(inicio, fim, Medida.Epsilon)) continue;
                if (peca.Tipo != TipoDePeca.Bancada) ComLouca = true;
                string referencia = string.IsNullOrWhiteSpace(peca.Referencia)
                    ? RegrasDaLeitura.Referencia(peca.Tipo, "", null).Trim() : peca.Referencia;
                string nome = referencia.Split(new[] { " (" }, StringSplitOptions.None)[0].ToLowerInvariant();
                motivos.Add($"em cima de {nome}: confira");
            }
            Avisos = motivos.Concat(avisos).Distinct().ToList();
        }

        private readonly Ponto _perto;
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
        // O pedido de conferir o vão ou a abertura na laje continua na linha. Só um aviso da descida
        // ou o uso do ambiente vizinho justifica mostrar outro canto que para no mesmo teto.
        internal bool PedeAlternativa => DoVizinho || Descida.DeFora.Count > 0 ||
            Descida.Avisos.Any(a => a.Motivo != MotivoDaDescida.EstruturaNaoLida);

        internal static bool PodeSubstituir(LocalDeShaft local, DescidaReta descida, DescidaReta anterior,
            CancellationToken cancelar)
        {
            if (descida.DeFora.Count != 0 || descida.VentilacaoAte < anterior.VentilacaoAte) return false;
            // Um aviso já conhecido só se mantém na mesma peça e no mesmo pavimento, sem atingir mais tubos.
            var antigos = anterior.Avisos.ToList();
            foreach (var aviso in descida.Avisos)
            {
                int indice = antigos.FindIndex(a => a.Motivo == aviso.Motivo && a.Pavimento == aviso.Pavimento &&
                    a.Peca == aviso.Peca && a.MedidaMm == aviso.MedidaMm);
                if (indice < 0) return false;
                antigos.RemoveAt(indice);
            }
            return RespeitaAreas(local, descida, cancelar);
        }

        internal static bool RespeitaAreas(LocalDeShaft local, DescidaReta descida, CancellationToken cancelar)
        {
            var caminho = descida.Caminho;
            var contato = local.Recuado(GeradorDeCandidatos.RecuoDeContatoMm, GeradorDeCandidatos.RecuoDeContatoMm);
            if (caminho.AreasSemTubo.Concat(caminho.Analisado.Vagas).Any(a => a.Sobrepoe(contato))) return false;
            // A primeira barreira é a laje do tipo. O fechamento vertical termina antes do andar do desvio.
            foreach (var piso in caminho.Pavimentos.Take(descida.Vencidos - 1))
            {
                cancelar.ThrowIfCancellationRequested();
                if (piso.AreasSemShaft.Concat(piso.Vagas).Any(a => a.Sobrepoe(contato)) ||
                    piso.Pavimento.Da(CategoriaDoPrisma.PortaOuJanela).Any(v =>
                        FrenteDeVao.De(v.Regiao.Contorno, 0).Sobrepoe(contato))) return false;
            }
            return true;
        }

        internal LocalAnalisado Linha(PedidoPorAparelho pedido, IReadOnlyList<Aparelho> aparelhos, string pertoDe, string segunda = null,
            OpcaoDoTipo evita = null)
        {
            string nome = segunda ?? TextoDaDescida.Lista(aparelhos.Select(a => a.Nome));
            if (evita != null) nome += $" · evita desvio em {evita.Descida.Pavimento}";
            var lugar = new LugarNoTipo(nome, aparelhos, DistanciaMm, segunda != null, Vao != null, pertoDe);
            var verificacao = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>());
            var descida = aparelhos.Count == 1 ? Descida : Descer(pedido, aparelhos.Select(a => a.Tipo));
            var avisos = Avisos;
            if (Vao != null && aparelhos.Any(a => Vao.Donos.Contains(a.Ambiente)) && aparelhos.Any(a => !Vao.Donos.Contains(a.Ambiente)))
            {
                string tipo = Vao.Cheio ? "bloco" : "vão";
                avisos = Avisos.Except(new[] { tipo + " do ambiente ao lado: confira" })
                    .Append(tipo + " dividido com o ambiente ao lado: confira").Distinct().ToList();
            }
            return new LocalAnalisado(Local, verificacao, Array.Empty<Rota>(), null, avisos, 0, descida, lugar);
        }

        private DescidaReta Descer(PedidoPorAparelho pedido, IEnumerable<TipoDeAparelho> tipos)
        {
            var tubos = Tubos(pedido, tipos, Vao != null);
            // Só o shaft que o usuário estreitou no modelo chega aqui sem espaço: o tubo que não cabe sai como fora.
            if (Vao == null && Local.Dimensoes.LarguraMm < pedido.MinimoMm - Medida.Epsilon)
                tubos = tubos.Select(t => new TuboPedido(t.Rede, t.DnMm, t.ExternoMm, true)).ToList();
            return DescidaReta.NaMelhorPosicao(Local, tubos, _perto, pedido.Caminho);
        }

        internal static IReadOnlyList<TuboPedido> Tubos(PedidoPorAparelho pedido, IEnumerable<TipoDeAparelho> tipos, bool vao)
        {
            var redes = tipos.Select(tipo => tipo switch
            {
                TipoDeAparelho.Pia => RedeDaPrumada.Gordura,
                TipoDeAparelho.Servico => RedeDaPrumada.Servico,
                _ => RedeDaPrumada.Esgoto
            }).Distinct().ToList();
            var tubos = new List<TuboPedido>();
            void SomarTubo(RedeDaPrumada r, bool opcional) => tubos.Add(new TuboPedido(r, 100, TuboPedido.ExternoDoDn100Mm, opcional));
            void Pluviais()
            {
                for (int i = 0; i < pedido.TubosDePluvial; i++) SomarTubo(RedeDaPrumada.Pluvial, vao);
            }
            if (vao)
            {
                for (int i = 0; i < pedido.TubosDeEsgoto; i++)
                    foreach (var rede in redes) SomarTubo(rede, tubos.Count > 0);
            }
            else
            {
                foreach (var rede in redes)
                {
                    for (int i = 0; i < pedido.TubosDeEsgoto; i++) SomarTubo(rede, rede != redes[0]);
                    if (rede == redes[0]) Pluviais();
                }
            }
            SomarTubo(RedeDaPrumada.Ventilacao, true);
            if (vao) Pluviais();
            return tubos;
        }
    }
}
